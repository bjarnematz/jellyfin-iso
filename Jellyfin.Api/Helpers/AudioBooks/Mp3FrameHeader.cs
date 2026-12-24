using System;
using System.Buffers.Binary;

namespace Jellyfin.Api.Helpers.AudioBooks;

/// <summary>
/// The header of an MPEG layer III frame.
/// </summary>
internal readonly struct Mp3FrameHeader
{
    /// <summary>
    /// The size of the header in bytes.
    /// </summary>
    public const int Size = 4;

    private static readonly int[] _mpeg1Bitrates = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] _mpeg2Bitrates = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
    private static readonly int[] _sampleRates = [44100, 48000, 32000];

    private readonly uint _value;

    private Mp3FrameHeader(uint value)
    {
        _value = value;
    }

    /// <summary>
    /// Gets the number of samples per second.
    /// </summary>
    public int SampleRate => _sampleRates[SampleRateIndex] >> (Version switch { 3 => 0, 2 => 1, _ => 2 });

    /// <summary>
    /// Gets the number of samples in the frame.
    /// </summary>
    public int SampleCount => IsMpeg1 ? 1152 : 576;

    /// <summary>
    /// Gets the length of the frame in bytes, including the header.
    /// </summary>
    public int Length => ((IsMpeg1 ? 144 : 72) * (IsMpeg1 ? _mpeg1Bitrates : _mpeg2Bitrates)[BitrateIndex] * 1000 / SampleRate) + (int)((_value >> 9) & 1);

    /// <summary>
    /// Gets the position of the information about the file, relative to the start of the frame.
    /// </summary>
    public int InfoPosition => Size + (IsMpeg1 ? (IsMono ? 17 : 32) : (IsMono ? 9 : 17));

    private int Version => (int)(_value >> 19) & 3;

    private bool IsMpeg1 => Version == 3;

    private bool IsMono => ((_value >> 6) & 3) == 3;

    private int BitrateIndex => (int)(_value >> 12) & 15;

    private int SampleRateIndex => (int)(_value >> 10) & 3;

    /// <summary>
    /// Reads the header of a frame.
    /// </summary>
    /// <param name="frame">The start of the frame.</param>
    /// <param name="header">The header.</param>
    /// <returns><c>true</c> if the data is the start of a frame.</returns>
    public static bool TryRead(ReadOnlySpan<byte> frame, out Mp3FrameHeader header)
    {
        header = default;
        if (frame.Length < Size)
        {
            return false;
        }

        header = new Mp3FrameHeader(BinaryPrimitives.ReadUInt32BigEndian(frame));
        var layer = (header._value >> 17) & 3;
        return header._value >> 21 == 0x7FF && header.Version != 1 && layer == 1 && header.BitrateIndex is not 0 and not 15 && header.SampleRateIndex != 3;
    }

    /// <summary>
    /// Determines whether the frame only holds information about the file, such as its duration.
    /// </summary>
    /// <param name="frame">The start of the first frame of a file.</param>
    /// <returns><c>true</c> if the frame doesn't contain audio.</returns>
    public bool IsInfoFrame(ReadOnlySpan<byte> frame)
        => HasTag(frame, InfoPosition, "Xing"u8) || HasTag(frame, InfoPosition, "Info"u8) || HasTag(frame, Size + 32, "VBRI"u8);

    /// <summary>
    /// Creates the header of a frame for the same kind of audio which has at least the specified length.
    /// </summary>
    /// <param name="length">The minimum length.</param>
    /// <returns>The header.</returns>
    public Mp3FrameHeader WithMinimumLength(int length)
    {
        for (var bitrateIndex = 1u; ; bitrateIndex++)
        {
            // Without a checksum and padding
            var header = new Mp3FrameHeader((_value & 0xFFFF0DFF) | 0x10000 | (bitrateIndex << 12));
            if (header.Length >= length || bitrateIndex == 14)
            {
                return header;
            }
        }
    }

    /// <summary>
    /// Writes the header.
    /// </summary>
    /// <param name="destination">The start of the frame.</param>
    public void Write(Span<byte> destination)
        => BinaryPrimitives.WriteUInt32BigEndian(destination, _value);

    private static bool HasTag(ReadOnlySpan<byte> frame, int position, ReadOnlySpan<byte> tag)
        => frame.Length >= position + tag.Length && frame.Slice(position, tag.Length).SequenceEqual(tag);
}
