namespace MediaBrowser.Model.Dto;

/// <summary>
/// A file of an audiobook which consists of several files.
/// </summary>
/// <param name="Path">The path of the file.</param>
/// <param name="RunTimeTicks">The duration of the file.</param>
public record AudioPart(string Path, long RunTimeTicks);
