using System.Collections.Frozen;
using Jellyfin.Extensions;
using Jellyfin.Plugin.SubtitleOcr.Pipeline;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SubtitleOcr;

/// <summary>Prepares library items for <see cref="SubtitleOcrPipeline"/>, including the titles of DVDs and Blu-rays.</summary>
public class SubtitleOcrRequestFactory
{
    private readonly ILibraryManager _libraryManager;
    private readonly IMediaEncoder _mediaEncoder;
    private readonly ILogger<SubtitleOcrRequestFactory> _logger;

    public SubtitleOcrRequestFactory(ILibraryManager libraryManager, IMediaEncoder mediaEncoder, ILogger<SubtitleOcrRequestFactory> logger)
    {
        _libraryManager = libraryManager;
        _mediaEncoder = mediaEncoder;
        _logger = logger;
    }

    /// <summary>Whether the file or disc of an item exists. The path of a disc title does not exist itself.</summary>
    public static bool SourceExists(BaseItem? item)
        => DiscTitlePath.GetPhysicalPath(item?.Path) is { } path && (File.Exists(path) || Directory.Exists(path));

    /// <summary>Creates the request for an item.</summary>
    /// <returns>The request, or null if the disc cannot be read.</returns>
    public SubtitleOcrRequest? Create(BaseItem item, Plugin plugin, IReadOnlySet<string> textLanguages, IProgress<double>? progress)
    {
        var inputPath = item.Path;
        var inputOptions = string.Empty;
        if (item is Video video && video.VideoType != VideoType.VideoFile)
        {
            var script = _mediaEncoder.GetDiscScriptPath(
                item.Path,
                new MediaSourceInfo { Path = item.Path, Protocol = MediaProtocol.File, VideoType = video.VideoType, IsoType = video.IsoType });
            if (script is null)
            {
                return null;
            }

            inputPath = script;
            inputOptions = EncodingHelper.DiscInputOptions;
        }

        // The server numbers the streams of external files too, before those of the media file
        var mediaStreams = item.GetMediaStreams();
        var externalIndexes = mediaStreams.Where(s => s.IsExternal).Select(s => s.Index).ToList();

        return new SubtitleOcrRequest
        {
            MediaPath = item.Path,
            InputPath = inputPath,
            InputOptions = inputOptions,
            OutputFolder = GetOutputFolder(item),
            OutputName = item.FileNameWithoutExtension,
            KnownStreams = mediaStreams
                .Where(s => s.Type == MediaStreamType.Subtitle && !s.IsExternal)
                .ToFrozenDictionary(s => s.Index - externalIndexes.Count(i => i < s.Index)),
            FfprobePath = _mediaEncoder.ProbePath,
            FfmpegPath = _mediaEncoder.EncoderPath,
            TempFolder = plugin.TempFolder,
            Config = plugin.Configuration,
            NOcrFolder = plugin.NOcrDatabaseFolder,
            DictionaryFolder = plugin.DictionaryFolder,
            TextSubtitleLanguages = textLanguages,
            ProtectedWords = plugin.Configuration.SpellCheck ? MetadataWords.From(item, _libraryManager) : FrozenSet<string>.Empty,
            Progress = progress ?? NullProgress.Instance,
        };
    }

    // The server looks for subtitles in both places. A disc has up to a dozen extras, whose files would clutter the media folder.
    private string GetOutputFolder(BaseItem item)
    {
        if (item.OwnerId.IsEmpty() && _libraryManager.GetLibraryOptions(item).SaveSubtitlesWithMedia)
        {
            var folder = item.ContainingFolderPath;
            var testFile = Path.Combine(folder, ".subtitleocr-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (File.Create(testFile, 1, FileOptions.DeleteOnClose))
                {
                    return folder;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogDebug(ex, "Cannot write to {Folder}, using the metadata folder", folder);
            }
        }

        return Directory.CreateDirectory(item.GetInternalMetadataPath()).FullName;
    }
}
