using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Emby.Server.Implementations.SmartPlaylists;

/// <summary>
/// The file with the rules, which can be changed with a text editor.
/// </summary>
public static class SmartPlaylistConfiguration
{
    /// <summary>
    /// The name of the file in the configuration folder.
    /// </summary>
    public const string FileName = "smart-playlists.json";

    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Reads the rules. The file is created if it doesn't exist.
    /// </summary>
    /// <param name="folder">The configuration folder.</param>
    /// <param name="language">The language of the server.</param>
    /// <returns>The rules.</returns>
    public static IReadOnlyList<SmartPlaylistRule> Load(string folder, string? language)
    {
        var path = Path.Combine(folder, FileName);
        if (File.Exists(path))
        {
            return JsonSerializer.Deserialize<List<SmartPlaylistRule>>(File.ReadAllText(path), _options) ?? [];
        }

        var rules = CreateDefaultRules(language?.StartsWith("de", StringComparison.OrdinalIgnoreCase) == true);
        File.WriteAllText(path, JsonSerializer.Serialize(rules, _options));
        return rules;
    }

    private static List<SmartPlaylistRule> CreateDefaultRules(bool isGerman)
        =>
        [
            new SmartPlaylistRule
            {
                Name = isGerman ? "Lange nicht gehört" : "Not played for a long time",
                MinPlayCount = 2,
                NotPlayedForDays = 180,
                Sort = SmartPlaylistSort.LastPlayed
            },
            new SmartPlaylistRule
            {
                Name = isGerman ? "Zurzeit am meisten gehört" : "Most played recently",
                MinPlayCount = 2,
                PlayCountDays = 60,
                Sort = SmartPlaylistSort.PlayCount,
                Limit = 50
            },
            new SmartPlaylistRule
            {
                Name = isGerman ? "Noch nie gehört" : "Never played",
                MaxPlayCount = 0,
                MaxPerArtist = 3
            },
            new SmartPlaylistRule
            {
                Name = isGerman ? "Neu hinzugefügt" : "Recently added",
                AddedWithinDays = 60,
                Sort = SmartPlaylistSort.Added
            },
            new SmartPlaylistRule
            {
                Name = isGerman ? "Favoriten gemischt" : "Favorites mix",
                IsFavorite = true
            },
            new SmartPlaylistRule
            {
                Name = isGerman ? "Rock der 80er" : "Rock of the 80s",
                Enabled = false,
                Genres = ["Rock", "Pop Rock", "Hard Rock"],
                YearFrom = 1980,
                YearTo = 1989,
                MaxPerArtist = 5
            }
        ];
}
