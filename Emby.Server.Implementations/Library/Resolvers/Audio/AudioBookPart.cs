using System;

namespace Emby.Server.Implementations.Library.Resolvers.Audio;

/// <summary>
/// An audio file which may be a part of an audiobook.
/// </summary>
/// <param name="Path">The path of the file.</param>
/// <param name="FolderDisc">The number of the disc from the name of the folder.</param>
/// <param name="Tags">The relevant tags of the file.</param>
public record AudioBookPart(string Path, int FolderDisc, AudioBookPartTags Tags);
