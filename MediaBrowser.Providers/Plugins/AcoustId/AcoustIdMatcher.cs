using System;
using System.Collections.Generic;
using System.Linq;
using Emby.Naming.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Providers.Matching;
using MediaBrowser.Providers.Plugins.AcoustId.Api;

namespace MediaBrowser.Providers.Plugins.AcoustId;

/// <summary>
/// Chooses the recording of a file.
/// </summary>
public static class AcoustIdMatcher
{
    private const double MinScore = 0.85;
    private const double MinTitle = 0.6;

    /// <summary>
    /// Finds the recording.
    /// </summary>
    /// <param name="info">The data from the file and its name.</param>
    /// <param name="results">The search results.</param>
    /// <returns>The certain match, and the possible matches if there is no certain one.</returns>
    public static (AcoustIdRecording? Match, IReadOnlyList<MatchCandidate> Candidates) FindMatch(SongInfo info, IReadOnlyList<AcoustIdResult> results)
    {
        var recordings = results
            .Where(i => i.Score >= MinScore)
            .SelectMany(i => i.Recordings ?? [], (result, recording) => (Recording: recording, result.Score))
            .Where(i => !string.IsNullOrEmpty(i.Recording.Title))
            .GroupBy(i => i.Recording.Id)
            .Select(i => (i.First().Recording, Score: i.Max(j => j.Score), Title: GetTitleSimilarity(info, i.First().Recording)))
            .OrderByDescending(i => i.Title >= MinTitle)
            .ThenByDescending(i => i.Recording.Sources)
            .ThenByDescending(i => i.Title)
            .ToList();
        if (recordings.Count == 0)
        {
            return (null, []);
        }

        // The sound is reliable, but users have also submitted files with wrong tags. A wrong title is therefore only accepted
        // if all recordings have the same one.
        var best = recordings[0];
        var isUnanimous = recordings.All(i => TitleMatcher.GetSimilarity(TitleMatcher.RemoveAdditions(i.Recording.Title!), TitleMatcher.RemoveAdditions(best.Recording.Title!)) >= MinTitle);
        if (best.Title >= MinTitle || isUnanimous)
        {
            return (best.Recording, []);
        }

        return (null, recordings.Take(5).Select(i => new MatchCandidate(i.Recording.Id, GetDescription(i.Recording), Math.Round(i.Score, 2))).ToList());
    }

    private static double GetTitleSimilarity(SongInfo info, AcoustIdRecording recording)
        => MusicPathParser.IsPlaceholder(info.Name)
            ? 0
            : Math.Max(
                TitleMatcher.GetSimilarity(info.Name, recording.Title),
                TitleMatcher.GetSimilarity(TitleMatcher.RemoveAdditions(info.Name), TitleMatcher.RemoveAdditions(recording.Title!)));

    private static string GetDescription(AcoustIdRecording recording)
        => $"{string.Join(", ", recording.Artists?.Select(i => i.Name) ?? [])} - {recording.Title}";
}
