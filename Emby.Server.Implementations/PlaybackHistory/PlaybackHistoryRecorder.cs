using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.PlaybackHistory;

/// <summary>
/// Adds the songs and audiobooks to the history when their playback stops.
/// </summary>
public sealed class PlaybackHistoryRecorder : IHostedService
{
    private readonly ISessionManager _sessionManager;
    private readonly PlaybackHistoryStore _store;
    private readonly ILogger<PlaybackHistoryRecorder> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaybackHistoryRecorder"/> class.
    /// </summary>
    /// <param name="sessionManager">The session manager.</param>
    /// <param name="store">The history.</param>
    /// <param name="logger">The logger.</param>
    public PlaybackHistoryRecorder(ISessionManager sessionManager, PlaybackHistoryStore store, ILogger<PlaybackHistoryRecorder> logger)
    {
        _sessionManager = sessionManager;
        _store = store;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStopped += OnPlaybackStopped;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStopped -= OnPlaybackStopped;
        return Task.CompletedTask;
    }

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs e)
    {
        // Songs which are played as the theme of a movie have no owner in the library
        if (e.Item is not Audio audio || audio.IsThemeMedia)
        {
            return;
        }

        try
        {
            foreach (var user in e.Users)
            {
                _store.Add(new PlaybackHistoryEntry(
                    user.Id,
                    audio.Id,
                    audio.GetBaseItemKind().ToString(),
                    audio.Name,
                    audio.Artists.FirstOrDefault() ?? audio.AlbumArtists.FirstOrDefault(),
                    audio.Album,
                    DateTime.UtcNow,
                    e.PlaybackPositionTicks,
                    audio.RunTimeTicks,
                    e.PlayedToCompletion,
                    e.ClientName,
                    e.DeviceName));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The playback of {Path} can't be added to the history", audio.Path);
        }
    }
}
