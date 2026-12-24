using System;
using System.Collections.Generic;
using System.Linq;

namespace Emby.Server.Implementations.Library;

/// <summary>
/// Orders the songs of a mix so that no artist dominates it.
/// </summary>
public static class MusicMixArranger
{
    /// <summary>
    /// The number of other songs that should separate two songs of the same artist.
    /// </summary>
    private const int ArtistDistance = 4;

    /// <summary>
    /// Arranges ranked songs. Better ranked songs come first, but a song is held back while its artist was played recently.
    /// </summary>
    /// <typeparam name="T">The type of the songs.</typeparam>
    /// <param name="ranked">The songs, best first.</param>
    /// <param name="artistSelector">Returns the artist of a song, or an empty string if it is unknown.</param>
    /// <param name="limit">The maximum number of songs to return.</param>
    /// <returns>The arranged songs.</returns>
    public static IReadOnlyList<T> Arrange<T>(IReadOnlyList<T> ranked, Func<T, string> artistSelector, int limit)
    {
        ArgumentNullException.ThrowIfNull(ranked);
        ArgumentNullException.ThrowIfNull(artistSelector);

        var remaining = new LinkedList<(T Item, string Artist)>(ranked.Select(i => (i, artistSelector(i))));
        var lastPosition = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<T>(Math.Min(limit, ranked.Count));

        while (remaining.First is not null && result.Count < limit)
        {
            LinkedListNode<(T Item, string Artist)>? choice = null;
            var bestDistance = -1;
            for (var node = remaining.First; node is not null; node = node.Next)
            {
                var artist = node.Value.Artist;
                var distance = artist.Length == 0 || !lastPosition.TryGetValue(artist, out var position)
                    ? int.MaxValue
                    : result.Count - position;

                // Falls back to the artist that was heard longest ago when only recent artists are left.
                if (distance > bestDistance)
                {
                    choice = node;
                    bestDistance = distance;
                }

                if (distance > ArtistDistance)
                {
                    break;
                }
            }

            result.Add(choice!.Value.Item);
            if (choice.Value.Artist.Length > 0)
            {
                lastPosition[choice.Value.Artist] = result.Count - 1;
            }

            remaining.Remove(choice);
        }

        return result;
    }
}
