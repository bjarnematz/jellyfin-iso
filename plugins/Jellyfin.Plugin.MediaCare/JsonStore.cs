using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace Jellyfin.Plugin.MediaCare;

/// <summary>
/// Keeps a small set of data in a file next to the database of the server.
/// </summary>
/// <typeparam name="T">The type of the data.</typeparam>
public class JsonStore<T>
    where T : class, new()
{
    private static readonly JsonSerializerOptions _options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly Lock _lock = new();
    private readonly string _path;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonStore{T}"/> class.
    /// </summary>
    /// <param name="path">The path to the file.</param>
    public JsonStore(string path)
    {
        _path = path;
    }

    /// <summary>
    /// Reads the data.
    /// </summary>
    /// <returns>The data, empty if there is none yet.</returns>
    public T Load()
    {
        lock (_lock)
        {
            return Read();
        }
    }

    /// <summary>
    /// Changes the data.
    /// </summary>
    /// <param name="change">Changes the current data.</param>
    /// <returns>The changed data.</returns>
    public T Update(Action<T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            var data = Read();
            change(data);

            // A crash while writing must not damage the previous state
            var temporary = _path + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(data, _options));
            File.Move(temporary, _path, true);
            return data;
        }
    }

    private T Read()
        => File.Exists(_path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(_path), _options) ?? new T() : new T();
}
