#pragma warning disable CS1591

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Extensions;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Playlists;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;
using MusicAlbum = MediaBrowser.Controller.Entities.Audio.MusicAlbum;

namespace Emby.Server.Implementations.Library
{
    public class MusicManager : IMusicManager
    {
        private const int MixSize = 200;
        private const int MaxSeedArtists = 3;
        private const int MaxSimilarArtists = 30;

        private static readonly TimeSpan _similarArtistsWait = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan _similarArtistsCacheDuration = TimeSpan.FromDays(1);

        private readonly ILibraryManager _libraryManager;
        private readonly ISimilarItemsManager _similarItemsManager;
        private readonly IUserDataManager _userDataManager;
        private readonly ILogger<MusicManager> _logger;
        private readonly ConcurrentDictionary<Guid, (DateTime Created, Task<Guid[]> Artists)> _similarArtists = new();

        public MusicManager(
            ILibraryManager libraryManager,
            ISimilarItemsManager similarItemsManager,
            IUserDataManager userDataManager,
            ILogger<MusicManager> logger)
        {
            _libraryManager = libraryManager;
            _similarItemsManager = similarItemsManager;
            _userDataManager = userDataManager;
            _logger = logger;
        }

        public IReadOnlyList<BaseItem> GetInstantMixFromSong(Audio item, User? user, DtoOptions dtoOptions)
        {
            var mix = GetMix(
                new MixSeed(item.Artists.Concat(item.AlbumArtists), item.Genres, item.ProductionYear, item),
                user,
                dtoOptions);

            return [item, .. mix.Where(i => !i.Id.Equals(item.Id))];
        }

        /// <inheritdoc />
        public IReadOnlyList<BaseItem> GetInstantMixFromArtist(MusicArtist artist, User? user, DtoOptions dtoOptions)
        {
            return GetMix(new MixSeed([artist.Name], artist.Genres, null, artist), user, dtoOptions);
        }

        public IReadOnlyList<BaseItem> GetInstantMixFromAlbum(MusicAlbum item, User? user, DtoOptions dtoOptions)
        {
            return GetMix(
                new MixSeed(item.AlbumArtists.Concat(item.Artists), item.Genres, item.ProductionYear, item),
                user,
                dtoOptions);
        }

        public IReadOnlyList<BaseItem> GetInstantMixFromFolder(Folder item, User? user, DtoOptions dtoOptions)
        {
            var songs = item
               .GetRecursiveChildren(
                user,
                new InternalItemsQuery(user)
                {
                    IncludeItemTypes = [BaseItemKind.Audio],
                    DtoOptions = dtoOptions
                },
                out _)
               .OfType<Audio>()
               .ToList();

            return GetMix(new MixSeed(MostFrequentArtists(songs), songs.SelectMany(i => i.Genres).Concat(item.Genres), null, item), user, dtoOptions);
        }

        public IReadOnlyList<BaseItem> GetInstantMixFromPlaylist(Playlist item, User? user, DtoOptions dtoOptions)
        {
            var songs = item.GetManageableItems().Select(i => i.Item2).OfType<Audio>().ToList();
            return GetMix(new MixSeed(MostFrequentArtists(songs), songs.SelectMany(i => i.Genres).Concat(item.Genres), null, item), user, dtoOptions);
        }

        public IReadOnlyList<BaseItem> GetInstantMixFromGenres(IEnumerable<string> genres, User? user, DtoOptions dtoOptions)
        {
            return GetInstantMixFromGenreIds(GetGenreIds(genres), user, dtoOptions);
        }

        public IReadOnlyList<BaseItem> GetInstantMixFromGenreIds(Guid[] genreIds, User? user, DtoOptions dtoOptions)
        {
            return QuerySongs(user, dtoOptions, MixSize, q => q.GenreIds = genreIds);
        }

        public IReadOnlyList<BaseItem> GetInstantMixFromItem(BaseItem item, User? user, DtoOptions dtoOptions)
        {
            if (item is MusicGenre)
            {
                return GetInstantMixFromGenreIds([item.Id], user, dtoOptions);
            }

            if (item is Playlist playlist)
            {
                return GetInstantMixFromPlaylist(playlist, user, dtoOptions);
            }

            if (item is MusicAlbum album)
            {
                return GetInstantMixFromAlbum(album, user, dtoOptions);
            }

            if (item is MusicArtist artist)
            {
                return GetInstantMixFromArtist(artist, user, dtoOptions);
            }

            if (item is Audio song)
            {
                return GetInstantMixFromSong(song, user, dtoOptions);
            }

            if (item is Folder folder)
            {
                return GetInstantMixFromFolder(folder, user, dtoOptions);
            }

            return new List<BaseItem>();
        }

        private static IEnumerable<string> MostFrequentArtists(IEnumerable<Audio> songs)
            => songs
                .SelectMany(i => i.Artists)
                .GroupBy(i => i, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(i => i.Count())
                .Select(i => i.Key);

        private IReadOnlyList<BaseItem> GetMix(MixSeed seed, User? user, DtoOptions dtoOptions)
        {
            var artistNames = seed.Artists
                .Where(i => !string.IsNullOrWhiteSpace(i) && !string.Equals(i, "Various Artists", StringComparison.OrdinalIgnoreCase))
                .DistinctNames()
                .Take(MaxSeedArtists)
                .ToArray();
            var artists = artistNames.Length == 0
                ? []
                : _libraryManager.GetArtists(artistNames).Values.SelectMany(i => i).DistinctBy(i => i.Id).ToArray();
            var artistIds = artists.Select(i => i.Id).ToArray();
            var genreIds = GetGenreIds(seed.Genres);

            var candidates = new Dictionary<Guid, MixCandidate>();

            if (artistIds.Length > 0)
            {
                AddCandidates(candidates, QuerySongs(user, dtoOptions, 50, q => q.ArtistIds = artistIds), 2);

                var similarIds = GetSimilarArtistIds(artists, seed.Item);
                if (similarIds.Length > 0)
                {
                    AddCandidates(candidates, QuerySongs(user, dtoOptions, MixSize, q => q.ArtistIds = similarIds), 2.5);
                }
            }

            if (genreIds.Length > 0)
            {
                AddCandidates(candidates, QuerySongs(user, dtoOptions, MixSize, q => q.GenreIds = genreIds), 1.5);

                if (seed.Year is > 0)
                {
                    var decade = Enumerable.Range(seed.Year.Value / 10 * 10, 10).ToArray();
                    AddCandidates(
                        candidates,
                        QuerySongs(
                            user,
                            dtoOptions,
                            100,
                            q =>
                            {
                                q.GenreIds = genreIds;
                                q.Years = decade;
                            }),
                        1);
                }

                if (user is not null)
                {
                    AddCandidates(
                        candidates,
                        QuerySongs(
                            user,
                            dtoOptions,
                            50,
                            q =>
                            {
                                q.GenreIds = genreIds;
                                q.IsFavorite = true;
                            }),
                        0.5);
                }
            }

            if (candidates.Count == 0)
            {
                // Nothing is known about the item, so all that is left is a random selection.
                return QuerySongs(user, dtoOptions, MixSize, _ => { });
            }

            if (user is not null)
            {
                var userData = _userDataManager.GetUserDataBatch(candidates.Values.Select(i => i.Item).ToList(), user);
                var recently = DateTime.UtcNow.AddHours(-12);
                foreach (var (id, data) in userData)
                {
                    if (data.LastPlayedDate > recently && candidates.TryGetValue(id, out var candidate))
                    {
                        candidate.Score -= 2;
                    }
                }
            }

            var ranked = candidates.Values
                .OrderByDescending(i => i.Score + (Random.Shared.NextDouble() * 2))
                .Select(i => i.Item)
                .ToList();

            return MusicMixArranger.Arrange(ranked, i => (i as Audio)?.Artists.FirstOrDefault() ?? string.Empty, MixSize);
        }

        private static void AddCandidates(Dictionary<Guid, MixCandidate> candidates, IReadOnlyList<BaseItem> items, double score)
        {
            foreach (var item in items)
            {
                if (candidates.TryGetValue(item.Id, out var candidate))
                {
                    candidate.Score += score;
                }
                else
                {
                    candidates[item.Id] = new MixCandidate(item) { Score = score };
                }
            }
        }

        private IReadOnlyList<BaseItem> QuerySongs(User? user, DtoOptions dtoOptions, int limit, Action<InternalItemsQuery> configure)
        {
            var query = new InternalItemsQuery(user)
            {
                IncludeItemTypes = [BaseItemKind.Audio],
                Limit = limit,
                OrderBy = [(ItemSortBy.Random, SortOrder.Ascending)],
                DtoOptions = dtoOptions
            };

            configure(query);
            return _libraryManager.GetItemList(query);
        }

        private Guid[] GetGenreIds(IEnumerable<string> genres)
            => genres.DistinctNames().Select(i =>
            {
                try
                {
                    return _libraryManager.GetMusicGenre(i).Id;
                }
                catch
                {
                    return Guid.Empty;
                }
            }).Where(i => !i.IsEmpty()).ToArray();

        private Guid[] GetSimilarArtistIds(IReadOnlyList<MusicArtist> artists, BaseItem libraryItem)
        {
            var enabledNames = _libraryManager.GetLibraryOptions(libraryItem)
                .GetTypeOptions(nameof(MusicArtist))?.SimilarItemProviders;
            if (enabledNames is null || enabledNames.Length == 0)
            {
                return [];
            }

            var providers = _similarItemsManager.GetSimilarItemsProviders<MusicArtist>()
                .OfType<IRemoteSimilarItemsProvider>()
                .Where(i => enabledNames.Contains(i.Name, StringComparer.OrdinalIgnoreCase))
                .ToArray();
            if (providers.Length == 0)
            {
                return [];
            }

            var now = DateTime.UtcNow;
            var lookups = artists
                .Select(artist => _similarArtists.AddOrUpdate(
                    artist.Id,
                    _ => (now, Task.Run(() => FetchSimilarArtistIds(artist, providers))),
                    (_, old) => now - old.Created < _similarArtistsCacheDuration
                        ? old
                        : (now, Task.Run(() => FetchSimilarArtistIds(artist, providers)))).Artists)
                .ToArray();

            // A slow or unreachable service must not hold up playback. The lookup keeps running for the next mix.
            Task.WaitAll(lookups, _similarArtistsWait);

            return lookups
                .Where(i => i.IsCompletedSuccessfully)
                .SelectMany(i => i.Result)
                .Except(artists.Select(i => i.Id))
                .Take(MaxSimilarArtists)
                .ToArray();
        }

        private async Task<Guid[]> FetchSimilarArtistIds(MusicArtist artist, IReadOnlyList<IRemoteSimilarItemsProvider> providers)
        {
            var references = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var provider in providers)
            {
                try
                {
                    await foreach (var reference in provider
                        .GetSimilarItemsAsync(artist, new SimilarItemsQuery { Limit = 100 }, CancellationToken.None)
                        .ConfigureAwait(false))
                    {
                        if (!references.TryGetValue(reference.ProviderName, out var ids))
                        {
                            references[reference.ProviderName] = ids = [];
                        }

                        ids.Add(reference.ProviderId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Similar artist lookup with {Provider} failed for {Artist}", provider.Name, artist.Name);
                }
            }

            if (references.Count == 0)
            {
                return [];
            }

            return _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.MusicArtist],
                HasAnyProviderIds = references.ToDictionary(i => i.Key, i => i.Value.ToArray(), StringComparer.OrdinalIgnoreCase),
                DtoOptions = new DtoOptions(false)
            }).Select(i => i.Id).ToArray();
        }

        private sealed record MixSeed(IEnumerable<string> Artists, IEnumerable<string> Genres, int? Year, BaseItem Item);

        private sealed class MixCandidate(BaseItem item)
        {
            public BaseItem Item { get; } = item;

            public double Score { get; set; }
        }
    }
}
