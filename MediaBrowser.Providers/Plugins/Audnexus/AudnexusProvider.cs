using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using MediaBrowser.Providers.Matching;
using MediaBrowser.Providers.Plugins.Audnexus.Api;

namespace MediaBrowser.Providers.Plugins.Audnexus;

/// <summary>
/// Gets the description, the people and the genres of an audiobook.
/// </summary>
public class AudnexusProvider : IRemoteMetadataProvider<AudioBook, SongInfo>
{
    private readonly AudnexusClient _client;
    private readonly UncertainMatchStore _uncertainMatches;
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudnexusProvider"/> class.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="uncertainMatches">The uncertain matches.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public AudnexusProvider(AudnexusClient client, UncertainMatchStore uncertainMatches, IHttpClientFactory httpClientFactory)
    {
        _client = client;
        _uncertainMatches = uncertainMatches;
        _httpClientFactory = httpClientFactory;
    }

    /// <inheritdoc />
    public string Name => AudnexusPlugin.ProviderName;

    /// <inheritdoc />
    public async Task<MetadataResult<AudioBook>> GetMetadata(SongInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new MetadataResult<AudioBook>();
        var region = AudnexusClient.GetRegion(info.MetadataCountryCode, info.MetadataLanguage);
        if (!info.TryGetProviderId(AudnexusPlugin.ProviderIdKey, out var asin))
        {
            var (match, candidates) = await SearchAsync(info, region, cancellationToken).ConfigureAwait(false);
            _uncertainMatches.Set(info.Path, Name, candidates);
            asin = match?.Asin;
        }
        else
        {
            _uncertainMatches.Set(info.Path, Name, []);
        }

        var book = asin is null ? null : await _client.GetBookAsync(asin, region, cancellationToken).ConfigureAwait(false);
        if (book is null)
        {
            return result;
        }

        result.HasMetadata = true;
        result.ResultLanguage = info.MetadataLanguage;
        result.Item = new AudioBook
        {
            // The title is not used, because it often contains the series and the number
            Name = info.Name,
            Overview = GetText(book.Summary ?? book.Description),
            PremiereDate = book.ReleaseDate,
            ProductionYear = info.Year ?? book.ReleaseDate?.Year,
            CommunityRating = float.TryParse(book.Rating, CultureInfo.InvariantCulture, out var rating) && rating > 0 ? rating * 2 : null
        };
        result.Item.SetProviderId(AudnexusPlugin.ProviderIdKey, book.Asin);

        // What the user has defined with folders and tags is kept
        if (string.IsNullOrEmpty(info.SeriesName) && !string.IsNullOrEmpty(book.SeriesPrimary?.Name))
        {
            result.Item.SeriesName = book.SeriesPrimary.Name;
            result.Item.IndexNumber = AudibleMatcher.GetNumber(book.SeriesPrimary.Position);
        }

        if (!string.IsNullOrEmpty(book.PublisherName))
        {
            result.Item.AddStudio(book.PublisherName);
        }

        foreach (var genre in book.Genres ?? [])
        {
            if (string.Equals(genre.Type, "tag", StringComparison.OrdinalIgnoreCase))
            {
                result.Item.AddTag(genre.Name);
            }
            else
            {
                result.Item.AddGenre(genre.Name);
            }
        }

        foreach (var author in book.Authors ?? [])
        {
            result.AddPerson(new PersonInfo { Name = author.Name, Type = PersonKind.Author });
        }

        foreach (var narrator in book.Narrators ?? [])
        {
            result.AddPerson(new PersonInfo { Name = narrator.Name, Type = PersonKind.Narrator });
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(SongInfo searchInfo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(searchInfo);

        var region = AudnexusClient.GetRegion(searchInfo.MetadataCountryCode, searchInfo.MetadataLanguage);
        if (searchInfo.TryGetProviderId(AudnexusPlugin.ProviderIdKey, out var asin))
        {
            var book = await _client.GetBookAsync(asin, region, cancellationToken).ConfigureAwait(false);
            return book is null ? [] : [CreateSearchResult(book.Asin, book.Title, book.Image, book.ReleaseDate?.Year)];
        }

        var products = string.IsNullOrEmpty(searchInfo.Name) ? [] : await _client.SearchAsync(searchInfo.Name, null, region, cancellationToken).ConfigureAwait(false);
        return products.Select(i => CreateSearchResult(
            i.Asin,
            string.IsNullOrEmpty(i.Subtitle) ? i.Title! : $"{i.Title}: {i.Subtitle}",
            i.Images?.Values.FirstOrDefault(),
            i.ReleaseDate?.Length >= 4 && int.TryParse(i.ReleaseDate.AsSpan(0, 4), CultureInfo.InvariantCulture, out var year) ? year : null));
    }

    /// <inheritdoc />
    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(url, cancellationToken);

    /// <summary>
    /// Converts a description from HTML to plain text.
    /// </summary>
    /// <param name="html">The description.</param>
    /// <returns>The text.</returns>
    internal static string? GetText(string? html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return null;
        }

        // Jellyfin's clients show Markdown, in which only an empty line starts a new paragraph
        var text = html.Replace("</p>", "\n\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br>", "\n\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br />", "\n\n", StringComparison.OrdinalIgnoreCase);
        var paragraphs = WebUtility.HtmlDecode(text.StripHtml())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join("\n\n", paragraphs);
    }

    private async Task<(AudibleProduct? Match, IReadOnlyList<MatchCandidate> Candidates)> SearchAsync(SongInfo info, string region, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(info.Name))
        {
            return (null, []);
        }

        IReadOnlyList<MatchCandidate> candidates = [];
        foreach (var (title, author) in GetSearches(info))
        {
            var products = await _client.SearchAsync(title, author, region, cancellationToken).ConfigureAwait(false);
            var (match, possible) = AudibleMatcher.FindMatch(info, products);
            if (match is not null)
            {
                return (match, []);
            }

            candidates = candidates.Concat(possible).DistinctBy(i => i.Id).OrderByDescending(i => i.Score).Take(5).ToList();
        }

        return (null, candidates);
    }

    private static IEnumerable<(string Title, string? Author)> GetSearches(SongInfo info)
    {
        var author = info.AlbumArtists.Concat(info.Artists).FirstOrDefault(i => !string.IsNullOrEmpty(i));
        if (author is not null)
        {
            yield return (info.Name, author);
        }

        if (!string.IsNullOrEmpty(info.SeriesName))
        {
            yield return ($"{info.SeriesName} {info.Name}", null);
        }

        yield return (info.Name, null);
    }

    private RemoteSearchResult CreateSearchResult(string asin, string title, string? image, int? year)
    {
        var result = new RemoteSearchResult
        {
            Name = title,
            ImageUrl = image,
            ProductionYear = year,
            SearchProviderName = Name
        };
        result.SetProviderId(AudnexusPlugin.ProviderIdKey, asin);
        return result;
    }
}
