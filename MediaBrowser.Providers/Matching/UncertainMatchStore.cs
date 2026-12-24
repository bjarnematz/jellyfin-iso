using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace MediaBrowser.Providers.Matching;

/// <summary>
/// Remembers the items which have to be checked by the user.
/// </summary>
/// <remarks>
/// The list is kept in a file which can be read and changed with a text editor.
/// </remarks>
public class UncertainMatchStore
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _path;
    private readonly ILogger<UncertainMatchStore> _logger;
    private readonly object _lock = new();
    private Dictionary<(string Path, string Provider), UncertainMatch>? _matches;
    private bool _isChanged;

    /// <summary>
    /// Initializes a new instance of the <see cref="UncertainMatchStore"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths.</param>
    /// <param name="logger">The logger.</param>
    public UncertainMatchStore(IApplicationPaths applicationPaths, ILogger<UncertainMatchStore> logger)
    {
        _path = Path.Combine(applicationPaths.DataPath, "uncertain-matches.json");
        _logger = logger;
    }

    /// <summary>
    /// Gets all matches.
    /// </summary>
    /// <returns>The matches.</returns>
    public IReadOnlyList<UncertainMatch> GetAll()
    {
        lock (_lock)
        {
            return Load().Values.ToList();
        }
    }

    /// <summary>
    /// Remembers the results for an item, or forgets it if there are none.
    /// </summary>
    /// <param name="path">The path of the item.</param>
    /// <param name="provider">The name of the service.</param>
    /// <param name="candidates">The results.</param>
    public void Set(string? path, string provider, IReadOnlyList<MatchCandidate> candidates)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        lock (_lock)
        {
            var matches = Load();
            if (candidates.Count > 0)
            {
                matches[(path, provider)] = new UncertainMatch(path, provider, DateTime.UtcNow, candidates);
                _isChanged = true;
            }
            else
            {
                _isChanged |= matches.Remove((path, provider));
            }
        }
    }

    /// <summary>
    /// Removes the matches for files which don't exist anymore, and writes the list to the disk.
    /// </summary>
    public void Save()
    {
        lock (_lock)
        {
            var matches = Load();
            foreach (var key in matches.Keys.Where(i => !File.Exists(i.Path)).ToList())
            {
                matches.Remove(key);
                _isChanged = true;
            }

            if (!_isChanged)
            {
                return;
            }

            var temporaryPath = _path + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(matches.Values.OrderBy(i => i.Path, StringComparer.Ordinal), _jsonOptions));
            File.Move(temporaryPath, _path, true);
            _isChanged = false;
        }
    }

    private Dictionary<(string Path, string Provider), UncertainMatch> Load()
    {
        if (_matches is not null)
        {
            return _matches;
        }

        _matches = [];
        if (!File.Exists(_path))
        {
            return _matches;
        }

        try
        {
            foreach (var match in JsonSerializer.Deserialize<List<UncertainMatch>>(File.ReadAllText(_path)) ?? [])
            {
                _matches[(match.Path, match.Provider)] = match;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogError(ex, "The list of uncertain matches {Path} can't be read", _path);
        }

        return _matches;
    }
}
