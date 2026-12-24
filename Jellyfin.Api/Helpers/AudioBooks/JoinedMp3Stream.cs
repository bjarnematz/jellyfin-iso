using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Api.Helpers.AudioBooks;

/// <summary>
/// Reads several MP3 files as if they were one.
/// </summary>
/// <remarks>
/// MP3 frames are independent of the file, so the files can simply follow each other. Everything between the frames is left
/// out: The tags of the later files, and the information about the duration, which would only be valid for the first file.
/// It is replaced by information about all files, because players can't determine the duration and jump to a position without it
/// if the bitrate is variable.
/// </remarks>
public sealed class JoinedMp3Stream : Stream
{
    private const int Id3v1Size = 128;
    private const int Id3v2HeaderSize = 10;

    private const int InfoFrameSize = 160;
    private const int SeekTableSize = 100;

    private readonly List<Slice> _slices = [];
    private FileStream? _file;
    private Slice? _currentSlice;
    private long _position;

    /// <summary>
    /// Initializes a new instance of the <see cref="JoinedMp3Stream"/> class.
    /// </summary>
    /// <param name="paths">The paths of the files.</param>
    /// <param name="runTimeTicks">The durations of the files, or an empty list if they are unknown.</param>
    public JoinedMp3Stream(IReadOnlyList<string> paths, IReadOnlyList<long> runTimeTicks)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(runTimeTicks);

        Mp3FrameHeader? header = null;
        for (var i = 0; i < paths.Count; i++)
        {
            AddFile(paths[i], ref header);
        }

        if (header.HasValue && runTimeTicks.Count == paths.Count && _slices.Count(i => i.IsAudio) == paths.Count)
        {
            AddInfoFrame(header.Value, runTimeTicks);
        }
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => true;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _slices.Count == 0 ? 0 : _slices[^1].Start + _slices[^1].Length;

    /// <inheritdoc />
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
        => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (Open() is not { } slice)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, slice.Start + slice.Length - _position);
        if (slice.Data is not null)
        {
            slice.Data.AsSpan((int)(_position - slice.Start), count).CopyTo(buffer);
            _position += count;
            return count;
        }

        var read = _file!.Read(buffer[..count]);
        _position += read;
        return read;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (Open() is not { } slice)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, slice.Start + slice.Length - _position);
        if (slice.Data is not null)
        {
            slice.Data.AsSpan((int)(_position - slice.Start), count).CopyTo(buffer.Span);
            _position += count;
            return count;
        }

        var read = await _file!.ReadAsync(buffer[..count], cancellationToken).ConfigureAwait(false);
        _position += read;
        return read;
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => Length + offset
        };

        return _position;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override void SetLength(long value)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _file?.Dispose();
            _file = null;
        }

        base.Dispose(disposing);
    }

    private static FileStream OpenFile(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.Asynchronous);

    private void AddFile(string path, ref Mp3FrameHeader? firstHeader)
    {
        using var file = OpenFile(path);
        var end = file.Length;
        Span<byte> buffer = stackalloc byte[64];

        // Some files have more than one tag at the start
        var audioStart = 0L;
        while (ReadAt(file, audioStart, buffer[..Id3v2HeaderSize]) && buffer.StartsWith("ID3"u8))
        {
            var size = (buffer[6] << 21) | (buffer[7] << 14) | (buffer[8] << 7) | buffer[9];
            var hasFooter = (buffer[5] & 0x10) != 0;
            audioStart += Id3v2HeaderSize + size + (hasFooter ? Id3v2HeaderSize : 0);
        }

        if (end - Id3v1Size > audioStart && ReadAt(file, end - Id3v1Size, buffer[..3]) && buffer.StartsWith("TAG"u8))
        {
            end -= Id3v1Size;
        }

        if (_slices.Count == 0)
        {
            AddSlice(new Slice(path, null, 0, 0, Math.Min(audioStart, end)));
        }

        if (ReadAt(file, audioStart, buffer) && Mp3FrameHeader.TryRead(buffer, out var header))
        {
            firstHeader ??= header;
            if (header.IsInfoFrame(buffer))
            {
                audioStart += header.Length;
            }
        }

        AddSlice(new Slice(path, null, audioStart, 0, end - audioStart) { IsAudio = true });
    }

    private static bool ReadAt(FileStream file, long position, Span<byte> buffer)
    {
        if (position + buffer.Length > file.Length)
        {
            return false;
        }

        file.Position = position;
        file.ReadExactly(buffer);
        return true;
    }

    private void AddSlice(Slice slice)
    {
        if (slice.Length > 0)
        {
            _slices.Add(slice with { Start = Length });
        }
    }

    /// <summary>
    /// Adds a frame with the duration and the positions of 100 points in time in front of the audio.
    /// </summary>
    private void AddInfoFrame(Mp3FrameHeader header, IReadOnlyList<long> runTimeTicks)
    {
        header = header.WithMinimumLength(InfoFrameSize);
        var frame = new byte[header.Length];
        var audio = _slices.Where(i => i.IsAudio).ToList();
        var totalTicks = runTimeTicks.Sum();
        var totalLength = frame.Length + audio.Sum(i => i.Length);

        header.Write(frame);
        var info = frame.AsSpan(header.InfoPosition);
        "Xing"u8.CopyTo(info);
        info[7] = 0b111; // Number of frames, number of bytes, seek table
        BinaryPrimitives.WriteUInt32BigEndian(info[8..], (uint)(totalTicks / (double)TimeSpan.TicksPerSecond * header.SampleRate / header.SampleCount));
        BinaryPrimitives.WriteUInt32BigEndian(info[12..], (uint)Math.Min(totalLength, uint.MaxValue));

        var part = 0;
        var partTicks = 0L;
        long partPosition = frame.Length;
        for (var i = 0; i < SeekTableSize; i++)
        {
            var ticks = totalTicks / (double)SeekTableSize * i;
            while (part < audio.Count - 1 && partTicks + runTimeTicks[part] <= ticks)
            {
                partTicks += runTimeTicks[part];
                partPosition += audio[part].Length;
                part++;
            }

            var positionInPart = (ticks - partTicks) / Math.Max(1, runTimeTicks[part]) * audio[part].Length;
            info[16 + i] = (byte)Math.Clamp((partPosition + positionInPart) * 256 / totalLength, 0, 255);
        }

        var slices = _slices.ToList();
        slices.Insert(slices.FindIndex(i => i.IsAudio), new Slice(string.Empty, frame, 0, 0, frame.Length));
        _slices.Clear();
        slices.ForEach(AddSlice);
    }

    /// <summary>
    /// Finds the data at the current position, and opens the file which contains it.
    /// </summary>
    private Slice? Open()
    {
        if (_position >= Length)
        {
            return null;
        }

        if (_currentSlice is null || !_currentSlice.Contains(_position))
        {
            _currentSlice = _slices.First(i => i.Contains(_position));
            _file?.Dispose();
            _file = _currentSlice.Data is null ? OpenFile(_currentSlice.Path) : null;
        }

        var filePosition = _currentSlice.Offset + _position - _currentSlice.Start;
        if (_file is not null && _file.Position != filePosition)
        {
            _file.Position = filePosition;
        }

        return _currentSlice;
    }

    private sealed record Slice(string Path, byte[]? Data, long Offset, long Start, long Length)
    {
        public bool IsAudio { get; init; }

        public bool Contains(long position)
            => position >= Start && position < Start + Length;
    }
}
