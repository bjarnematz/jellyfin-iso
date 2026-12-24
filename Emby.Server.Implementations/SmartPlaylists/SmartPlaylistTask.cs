using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.PlaybackHistory;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Playlists;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.Playlists;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.SmartPlaylists;

/// <summary>
/// Creates and updates the playlists for the rules of the users.
/// </summary>
public class SmartPlaylistTask : IScheduledTask
{
    private readonly IServerConfigurationManager _configurationManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IPlaylistManager _playlistManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly PlaybackHistoryStore _history;
    private readonly ILocalizationManager _localization;
    private readonly ILogger<SmartPlaylistTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmartPlaylistTask"/> class.
    /// </summary>
    /// <param name="configurationManager">The configuration manager.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="playlistManager">The playlist manager.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="userDataManager">The user data manager.</param>
    /// <param name="history">The playback history.</param>
    /// <param name="localization">The localization manager.</param>
    /// <param name="logger">The logger.</param>
    public SmartPlaylistTask(
        IServerConfigurationManager configurationManager,
        ILibraryManager libraryManager,
        IPlaylistManager playlistManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        PlaybackHistoryStore history,
        ILocalizationManager localization,
        ILogger<SmartPlaylistTask> logger)
    {
        _configurationManager = configurationManager;
        _libraryManager = libraryManager;
        _playlistManager = playlistManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _history = history;
        _localization = localization;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => IsGerman ? "Automatische Playlists aktualisieren" : "Update smart playlists";

    /// <inheritdoc />
    public string Description => IsGerman
        ? $"Füllt die Playlists nach den Regeln in {SmartPlaylistConfiguration.FileName}."
        : $"Fills the playlists according to the rules in {SmartPlaylistConfiguration.FileName}.";

    /// <inheritdoc />
    public string Category => _localization.GetLocalizedString("TasksLibraryCategory");

    /// <inheritdoc />
    public string Key => "SmartPlaylists";

    private bool IsGerman => _configurationManager.Configuration.UICulture?.StartsWith("de", StringComparison.OrdinalIgnoreCase) == true;

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(4).Ticks
        };
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var paths = _configurationManager.ApplicationPaths;
        var allRules = SmartPlaylistConfiguration.Load(paths.ConfigurationDirectoryPath, _configurationManager.Configuration.UICulture);
        var state = new SmartPlaylistState(Path.Combine(paths.DataPath, "smart-playlists-state.json"));
        var rules = allRules.Where(i => i.Enabled && !string.IsNullOrWhiteSpace(i.Name)).DistinctBy(i => i.Name).ToList();
        var users = _userManager.GetUsers().ToList();

        RemoveObsolete(state, rules, users);

        for (var i = 0; i < users.Count; i++)
        {
            var user = users[i];
            var songs = GetSongs(user);
            foreach (var rule in rules.Where(j => IsForUser(j, user, songs)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await UpdatePlaylist(state, rule, user, songs).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "The playlist {Name} for {User} can't be updated", rule.Name, user.Username);
                }
            }

            progress.Report(100.0 * (i + 1) / users.Count);
        }
    }

    private static bool IsForUser(SmartPlaylistRule rule, User user, IReadOnlyList<SmartPlaylistSong> songs)
        => rule.Users.Count > 0
            ? rule.Users.Contains(user.Username, StringComparer.OrdinalIgnoreCase)
            : songs.Any(i => i.PlayCount > 0 || i.IsFavorite);

    private List<SmartPlaylistSong> GetSongs(User user)
    {
        var items = _libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = [BaseItemKind.Audio],
            IsVirtualItem = false,
            Recursive = true
        });
        var userData = _userDataManager.GetUserDataBatch(items, user);
        return items
            .OfType<Audio>()
            .Where(i => i is not AudioBook)
            .Select(i => userData.TryGetValue(i.Id, out var data)
                ? new SmartPlaylistSong(i, data.IsFavorite, data.PlayCount, data.LastPlayedDate)
                : new SmartPlaylistSong(i, false, 0, null))
            .ToList();
    }

    private async Task UpdatePlaylist(SmartPlaylistState state, SmartPlaylistRule rule, User user, IReadOnlyList<SmartPlaylistSong> songs)
    {
        var key = SmartPlaylistState.GetKey(user.Id, rule.Name);
        var playlistId = state.Get(key);
        var playlist = playlistId.HasValue ? _libraryManager.GetItemById(playlistId.Value) as Playlist : null;
        if (playlistId.HasValue && playlist is null)
        {
            // The user has deleted the playlist and doesn't want it
            return;
        }

        var now = DateTime.UtcNow;
        var playCounts = rule.PlayCountDays.HasValue ? _history.GetPlayCounts(user.Id, now.AddDays(-rule.PlayCountDays.Value)) : null;
        var ids = SmartPlaylistFilter.Select(rule, songs, playCounts, now, Random.Shared).Select(i => i.Id).ToList();
        if (playlist is null)
        {
            if (ids.Count > 0)
            {
                var result = await _playlistManager.CreatePlaylist(new PlaylistCreationRequest
                {
                    Name = rule.Name,
                    ItemIdList = ids,
                    MediaType = MediaType.Audio,
                    UserId = user.Id
                }).ConfigureAwait(false);
                state.Set(key, Guid.Parse(result.Id));
            }
        }
        else if (!playlist.LinkedChildren.Select(i => i.ItemId).SequenceEqual(ids.Select(i => (Guid?)i)))
        {
            await _playlistManager.UpdatePlaylist(new PlaylistUpdateRequest
            {
                Id = playlist.Id,
                UserId = user.Id,
                Ids = ids
            }).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Deletes the playlists whose rule has been removed or disabled.
    /// </summary>
    private void RemoveObsolete(SmartPlaylistState state, IReadOnlyList<SmartPlaylistRule> rules, IReadOnlyList<User> users)
    {
        var keys = users
            .SelectMany(i => rules.Where(j => j.Users.Count == 0 || j.Users.Contains(i.Username, StringComparer.OrdinalIgnoreCase)).Select(j => SmartPlaylistState.GetKey(i.Id, j.Name)))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var key in state.Keys.Where(i => !keys.Contains(i)).ToList())
        {
            if (_libraryManager.GetItemById(state.Get(key)!.Value) is Playlist playlist)
            {
                _libraryManager.DeleteItem(playlist, new DeleteOptions { DeleteFileLocation = true });
            }

            state.Set(key, null);
        }
    }
}
