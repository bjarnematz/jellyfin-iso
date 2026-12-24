using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Emby.Naming.Audio;
using Emby.Naming.Common;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Providers.Plugins.Audnexus;

namespace MediaBrowser.Providers.Books.Audiobookshelf;

/// <summary>
/// Reads the metadata.json file which Audiobookshelf saves next to an audiobook.
/// </summary>
/// <remarks>
/// The file can also be written by hand to correct the data of a book.
/// </remarks>
public partial class AudiobookshelfProvider : ILocalMetadataProvider<AudioBook>, IHasItemChangeMonitor
{
    private const string FileName = "metadata.json";

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new NumberToStringConverter() }
    };

    private readonly ILibraryManager _libraryManager;
    private readonly NamingOptions _namingOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudiobookshelfProvider"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="namingOptions">The naming options.</param>
    public AudiobookshelfProvider(ILibraryManager libraryManager, NamingOptions namingOptions)
    {
        _libraryManager = libraryManager;
        _namingOptions = namingOptions;
    }

    /// <inheritdoc />
    public string Name => "Audiobookshelf";

    /// <inheritdoc />
    public bool HasChanged(BaseItem item, IDirectoryService directoryService)
        => item is AudioBook audioBook && GetFile(audioBook, directoryService) is { } file && file.LastWriteTimeUtc > item.DateLastSaved;

    /// <inheritdoc />
    public async Task<MetadataResult<AudioBook>> GetMetadata(ItemInfo info, IDirectoryService directoryService, CancellationToken cancellationToken)
    {
        var result = new MetadataResult<AudioBook>();
        if (_libraryManager.FindByPath(info.Path, false) is not AudioBook audioBook || GetFile(audioBook, directoryService) is not { } file)
        {
            return result;
        }

        var stream = File.OpenRead(file.FullName);
        await using (stream.ConfigureAwait(false))
        {
            var metadata = await JsonSerializer.DeserializeAsync<AudiobookshelfMetadata>(stream, _jsonOptions, cancellationToken).ConfigureAwait(false);
            metadata = metadata?.Metadata ?? metadata;
            if (metadata is not null)
            {
                Convert(metadata, result);
            }
        }

        return result;
    }

    /// <summary>
    /// Converts the data.
    /// </summary>
    /// <param name="metadata">The data from the file.</param>
    /// <param name="result">The result.</param>
    internal static void Convert(AudiobookshelfMetadata metadata, MetadataResult<AudioBook> result)
    {
        result.HasMetadata = true;
        var item = result.Item = new AudioBook
        {
            Name = metadata.Title,
            Overview = AudnexusProvider.GetText(metadata.Description),
            ProductionYear = int.TryParse(metadata.PublishedYear, NumberStyles.None, CultureInfo.InvariantCulture, out var year) ? year : null,
            Genres = metadata.Genres?.ToArray() ?? [],
            Tags = metadata.Tags?.ToArray() ?? []
        };

        if (metadata.Series?.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i)) is { } series)
        {
            var match = SeriesNumberRegex().Match(series);
            item.SeriesName = match.Success ? series[..match.Index].Trim() : series.Trim();
            item.IndexNumber = match.Success ? int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : null;
        }

        if (!string.IsNullOrEmpty(metadata.Publisher))
        {
            item.AddStudio(metadata.Publisher);
        }

        item.TrySetProviderId(AudnexusPlugin.ProviderIdKey, metadata.Asin);
        item.TrySetProviderId("ISBN", metadata.Isbn);

        foreach (var author in metadata.Authors ?? [])
        {
            result.AddPerson(new PersonInfo { Name = author, Type = PersonKind.Author });
        }

        foreach (var narrator in metadata.Narrators ?? [])
        {
            result.AddPerson(new PersonInfo { Name = narrator, Type = PersonKind.Narrator });
        }
    }

    private FileSystemMetadata? GetFile(AudioBook audioBook, IDirectoryService directoryService)
    {
        var folder = audioBook.ContainingFolderPath;
        var files = directoryService.GetFiles(folder);
        var file = files.FirstOrDefault(i => string.Equals(i.Name, FileName, StringComparison.OrdinalIgnoreCase));
        if (file is null)
        {
            return null;
        }

        // The file doesn't belong to a single book if there are others in the folder
        var paths = audioBook.AdditionalParts.Append(audioBook.Path).ToHashSet(StringComparer.Ordinal);
        return files.All(i => paths.Contains(i.FullName) || !AudioFileParser.IsAudioFile(i.FullName, _namingOptions)) ? file : null;
    }

    [GeneratedRegex(@"\s+#(\d{1,5})(\.\d+)?\s*$")]
    private static partial Regex SeriesNumberRegex();

    /// <summary>
    /// The year is a number in some files.
    /// </summary>
    private sealed class NumberToStringConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.TokenType == JsonTokenType.Number ? reader.GetDouble().ToString(CultureInfo.InvariantCulture) : reader.GetString();

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
            => writer.WriteStringValue(value);
    }
}
