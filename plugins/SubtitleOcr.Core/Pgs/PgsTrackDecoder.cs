using SubtitleOcr.Core.Extraction;
using SubtitleOcr.Core.Subtitles;

namespace SubtitleOcr.Core.Pgs;

/// <summary>
/// Turns a PGS subtitle track's packets into timed images. Unlike VobSub, a PGS subtitle spans
/// display sets: a "show" set puts it on screen and a later "clear" (or the next "show") sets the
/// end time. Palette-only fade updates in between are ignored so they neither create nor end a
/// subtitle. A demuxed packet carries one complete display set in Matroska files, but only one segment
/// of it in the files of a Blu-ray.
/// </summary>
public static class PgsTrackDecoder
{
    private const byte PresentationSegment = 0x16;

    public static List<SubtitleImage> Decode(IReadOnlyList<SubtitlePacket> packets)
    {
        var images = new List<SubtitleImage>();
        PgsDisplaySet? pending = null;
        var pendingStart = TimeSpan.Zero;

        foreach (var packet in MergeSegments(packets))
        {
            var set = PgsDecoder.Decode(packet.Data);
            if (set.Kind == PgsDisplayKind.Ignore)
            {
                continue;
            }

            // Any show or clear boundary ends the subtitle currently on screen.
            if (pending is not null)
            {
                images.Add(new SubtitleImage
                {
                    Bitmap = pending.Bitmap!,
                    FrameHeight = pending.FrameHeight,
                    VerticalCenter = pending.VerticalCenter,
                    HorizontalCenter = pending.HorizontalCenter,
                    Start = pendingStart,
                    End = packet.Pts,
                    Forced = pending.Forced,
                });
                pending = null;
            }

            if (set.Kind == PgsDisplayKind.Show)
            {
                pending = set;
                pendingStart = packet.Pts;
            }
        }

        // A show with no trailing clear: leave End == Start for the timing pass to apply a default.
        if (pending is not null)
        {
            images.Add(new SubtitleImage
            {
                Bitmap = pending.Bitmap!,
                FrameHeight = pending.FrameHeight,
                Start = pendingStart,
                End = pendingStart,
                Forced = pending.Forced,
            });
        }

        return images;
    }

    /// <summary>Joins the segments of each display set. Every set starts with its presentation segment, whose
    /// time is the one at which the set is shown.</summary>
    private static IEnumerable<SubtitlePacket> MergeSegments(IReadOnlyList<SubtitlePacket> packets)
    {
        for (var i = 0; i < packets.Count;)
        {
            var end = i + 1;
            while (end < packets.Count && !(packets[end].Data is [PresentationSegment, ..]))
            {
                end++;
            }

            yield return end == i + 1
                ? packets[i]
                : new SubtitlePacket
                {
                    Data = packets.Skip(i).Take(end - i).SelectMany(p => p.Data).ToArray(),
                    Pts = packets[i].Pts,
                    Duration = packets[i].Duration,
                };
            i = end;
        }
    }
}
