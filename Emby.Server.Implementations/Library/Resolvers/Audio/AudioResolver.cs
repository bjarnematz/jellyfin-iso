#nullable disable

#pragma warning disable CS1591

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Emby.Naming.Audio;
using Emby.Naming.AudioBook;
using Emby.Naming.Common;
using Emby.Naming.Video;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Resolvers;
using MediaBrowser.Model.IO;

namespace Emby.Server.Implementations.Library.Resolvers.Audio
{
    /// <summary>
    /// Class AudioResolver.
    /// </summary>
    public partial class AudioResolver : ItemResolver<MediaBrowser.Controller.Entities.Audio.Audio>, IMultiItemResolver
    {
        /// <summary>
        /// A file with this name turns all audio files of a folder into one book.
        /// </summary>
        public const string BookMarker = "audiobook.txt";

        /// <summary>
        /// A file with this name turns every audio file of a folder into its own book.
        /// </summary>
        public const string EpisodesMarker = "episodes.txt";

        /// <summary>
        /// Files next to the folders of the discs are sorted behind them.
        /// </summary>
        private const int OwnFilesDisc = int.MaxValue;

        private readonly NamingOptions _namingOptions;
        private readonly IDirectoryService _directoryService;
        private readonly AudioBookPartReader _partReader;

        public AudioResolver(NamingOptions namingOptions, IDirectoryService directoryService, AudioBookPartReader partReader)
        {
            _namingOptions = namingOptions;
            _directoryService = directoryService;
            _partReader = partReader;
        }

        [GeneratedRegex(@"(?<!\p{L})(?:CD|Dis[ck]|Teil|Part|Pt|Kapitel|Chapter|Track)?[\s._\-]*\d*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex PartSuffixRegex();

        /// <summary>
        /// Gets the priority.
        /// </summary>
        /// <value>The priority.</value>
        public override ResolverPriority Priority => ResolverPriority.Fifth;

        public MultiItemResolverResult ResolveMultiple(
            Folder parent,
            List<FileSystemMetadata> files,
            CollectionType? collectionType,
            IDirectoryService directoryService)
        {
            var result = ResolveMultipleInternal(parent, files, collectionType);

            if (result is not null)
            {
                foreach (var item in result.Items)
                {
                    SetInitialItemValues((MediaBrowser.Controller.Entities.Audio.Audio)item, null);
                }
            }

            return result;
        }

        private MultiItemResolverResult ResolveMultipleInternal(
            Folder parent,
            List<FileSystemMetadata> files,
            CollectionType? collectionType)
        {
            if (collectionType == CollectionType.books)
            {
                return ResolveBooksInFolder(parent, files);
            }

            return null;
        }

        /// <summary>
        /// Resolves the specified args.
        /// </summary>
        /// <param name="args">The args.</param>
        /// <returns>Entities.Audio.Audio.</returns>
        protected override MediaBrowser.Controller.Entities.Audio.Audio Resolve(ItemResolveArgs args)
        {
            // Return audio if the path is a file and has a matching extension

            var collectionType = args.GetCollectionType();

            var isBooksCollectionType = collectionType == CollectionType.books;

            if (args.IsDirectory)
            {
                if (!isBooksCollectionType)
                {
                    return null;
                }

                return FindAudioBook(args);
            }

            if (AudioFileParser.IsAudioFile(args.Path, _namingOptions))
            {
                var extension = Path.GetExtension(args.Path.AsSpan());

                if (extension.Equals(".cue", StringComparison.OrdinalIgnoreCase))
                {
                    // if audio file exists of same name, return null
                    return null;
                }

                var isMixedCollectionType = collectionType is null;

                // For conflicting extensions, give priority to videos
                if (isMixedCollectionType && VideoResolver.IsVideoFile(args.Path, _namingOptions))
                {
                    return null;
                }

                MediaBrowser.Controller.Entities.Audio.Audio item = null;

                var isMusicCollectionType = collectionType == CollectionType.music;

                // Use regular audio type for mixed libraries, owned items and music
                if (isMixedCollectionType ||
                    args.Parent is null ||
                    isMusicCollectionType)
                {
                    item = new MediaBrowser.Controller.Entities.Audio.Audio();
                }
                else if (isBooksCollectionType)
                {
                    item = new AudioBook();
                }

                if (item is not null)
                {
                    item.IsShortcut = extension.Equals(".strm", StringComparison.OrdinalIgnoreCase);

                    item.IsInMixedFolder = true;
                }

                return item;
            }

            return null;
        }

        private AudioBook FindAudioBook(ItemResolveArgs args)
        {
            if (args.Parent is AggregateFolder or CollectionFolder)
            {
                return null;
            }

            var children = args.GetActualFileSystemChildren().ToList();
            var parts = GetParts(children, OwnFilesDisc);
            foreach (var folder in children.Where(i => i.IsDirectory))
            {
                var folderParts = GetParts(_directoryService.GetFileSystemEntries(folder.FullName), 0);
                if (folderParts.Count == 0)
                {
                    continue;
                }

                if (!AudioBookPathParser.TryParseDisc(folder.Name, out _, out var disc))
                {
                    // The folder contains other books
                    return null;
                }

                parts.AddRange(folderParts.Select(i => i with { FolderDisc = disc }));
            }

            if (parts.Count == 0 || (parts.Count > 1 && HasMarker(children, EpisodesMarker)))
            {
                return null;
            }

            if (!AudioBookPartGrouper.IsSingleBook(parts) && !HasMarker(children, BookMarker))
            {
                return null;
            }

            return CreateAudioBook(AudioBookPartGrouper.Sort(parts), args.Path, false, GetLibraryPath(args.Parent));
        }

        private MultiItemResolverResult ResolveBooksInFolder(Folder parent, List<FileSystemMetadata> entries)
        {
            var parts = GetParts(entries, OwnFilesDisc);
            if (parts.Count == 0)
            {
                return null;
            }

            IReadOnlyList<IReadOnlyList<AudioBookPart>> books = HasMarker(entries, EpisodesMarker)
                ? parts.Select(i => new[] { i }).ToList()
                : AudioBookPartGrouper.Group(parts);

            var libraryPath = GetLibraryPath(parent);
            var files = parts.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
            return new MultiItemResolverResult
            {
                Items = books.Select(i => (BaseItem)CreateAudioBook(i, null, true, libraryPath)).ToList(),
                ExtraFiles = entries.Where(i => i.IsDirectory || !files.Contains(i.FullName)).ToList()
            };
        }

        private static AudioBook CreateAudioBook(IReadOnlyList<AudioBookPart> parts, string folder, bool isInMixedFolder, string libraryPath)
        {
            var info = AudioBookPathParser.ParsePath(folder ?? parts[0].Path, folder is not null, libraryPath);
            var name = info.Title;

            // A book without its own folder is named after its files, without the number of the part
            if (folder is null && parts.Count > 1)
            {
                var album = parts[0].Tags.Album;
                name = string.IsNullOrWhiteSpace(album) ? GetCommonName(parts) ?? name : album.Trim();
            }

            return new AudioBook
            {
                Path = parts[0].Path,
                AdditionalParts = parts.Skip(1).Select(i => i.Path).ToArray(),
                IsInMixedFolder = isInMixedFolder,
                ProductionYear = info.Year,
                Name = name
            };
        }

        private static string GetCommonName(IReadOnlyList<AudioBookPart> parts)
        {
            var names = parts.Select(i => Path.GetFileNameWithoutExtension(i.Path)).ToList();
            var length = names[0].Length;
            foreach (var name in names)
            {
                length = Math.Min(length, name.AsSpan().CommonPrefixLength(names[0]));
            }

            var common = PartSuffixRegex().Replace(names[0][..length], string.Empty).Trim(' ', '-', '_', '.', '(', '[', ',');
            return common.Length == 0 ? null : common;
        }

        private List<AudioBookPart> GetParts(IEnumerable<FileSystemMetadata> entries, int disc)
            => entries
                .Where(i => !i.IsDirectory && IsPlayableFile(i.FullName))
                .Select(i => new AudioBookPart(i.FullName, disc, _partReader.Read(i)))
                .ToList();

        private bool IsPlayableFile(string path)
        {
            var extension = Path.GetExtension(path.AsSpan());
            return AudioFileParser.IsAudioFile(path, _namingOptions)
                && !extension.Equals(".cue", StringComparison.OrdinalIgnoreCase)
                && !extension.Equals(".strm", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasMarker(IEnumerable<FileSystemMetadata> entries, string name)
            => entries.Any(i => !i.IsDirectory && i.Name is not null && i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        private static string GetLibraryPath(Folder parent)
        {
            if (parent is null)
            {
                return null;
            }

            return parent.IsTopParent ? parent.Path : parent.GetParents().FirstOrDefault(i => i.IsTopParent)?.Path;
        }
    }
}
