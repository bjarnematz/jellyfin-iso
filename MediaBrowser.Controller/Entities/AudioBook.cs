#nullable disable

#pragma warning disable CA1724, CS1591

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Dto;

namespace MediaBrowser.Controller.Entities
{
    public class AudioBook : Audio.Audio, IHasSeries, IHasLookupInfo<SongInfo>
    {
        /// <summary>
        /// Gets or sets the paths of the files which follow after <see cref="BaseItem.Path"/>.
        /// </summary>
        public string[] AdditionalParts { get; set; } = [];

        /// <summary>
        /// Gets or sets the duration of every file, starting with <see cref="BaseItem.Path"/>. It is empty for books with a single file.
        /// </summary>
        public long[] PartRunTimeTicks { get; set; } = [];

        /// <summary>
        /// Gets a value indicating whether the durations of all files are known.
        /// </summary>
        [JsonIgnore]
        public bool HasPartRunTimes => AdditionalParts.Length == 0
            ? PartRunTimeTicks.Length == 0
            : PartRunTimeTicks.Length == AdditionalParts.Length + 1;

        [JsonIgnore]
        public override string ContainingFolderPath
        {
            get
            {
                var folder = System.IO.Path.GetDirectoryName(Path);

                // The files of a book with several discs are in one folder per disc
                return Array.Exists(AdditionalParts, i => !string.Equals(System.IO.Path.GetDirectoryName(i), folder, StringComparison.Ordinal))
                    ? System.IO.Path.GetDirectoryName(folder)
                    : folder;
            }
        }

        [JsonIgnore]
        public override bool SupportsPositionTicksResume => true;

        [JsonIgnore]
        public override bool SupportsPlayedStatus => true;

        [JsonIgnore]
        public string SeriesPresentationUniqueKey { get; set; }

        [JsonIgnore]
        public string SeriesName { get; set; }

        [JsonIgnore]
        public Guid SeriesId { get; set; }

        public override IReadOnlyList<MediaSourceInfo> GetMediaSources(bool enablePathSubstitution)
        {
            var sources = base.GetMediaSources(enablePathSubstitution);
            if (AdditionalParts.Length > 0 && HasPartRunTimes)
            {
                foreach (var source in sources)
                {
                    // No player knows about the other files, so the server has to deliver them as one stream
                    source.AudioParts = AdditionalParts.Prepend(Path).Zip(PartRunTimeTicks, (path, ticks) => new AudioPart(path, ticks)).ToArray();
                    source.SupportsDirectPlay = false;
                    source.SupportsDirectStream = false;
                }
            }

            return sources;
        }

        internal override ItemUpdateType UpdateFromResolvedItem(BaseItem newItem)
        {
            var updateType = base.UpdateFromResolvedItem(newItem);

            if (newItem is AudioBook newBook && !AdditionalParts.SequenceEqual(newBook.AdditionalParts, StringComparer.Ordinal))
            {
                AdditionalParts = newBook.AdditionalParts;
                PartRunTimeTicks = AdditionalParts.Length == 0 ? [0] : [];
                updateType |= ItemUpdateType.MetadataImport;
            }

            return updateType;
        }

        /// <inheritdoc />
        protected override string CreateSortName()
        {
            if (string.IsNullOrEmpty(SeriesName) || !IndexNumber.HasValue)
            {
                return Name;
            }

            return string.Create(CultureInfo.InvariantCulture, $"{SeriesName} {IndexNumber.Value:0000} - {Name}");
        }

        public string FindSeriesSortName()
        {
            return SeriesName;
        }

        public string FindSeriesName()
        {
            return SeriesName;
        }

        public string FindSeriesPresentationUniqueKey()
        {
            return SeriesPresentationUniqueKey;
        }

        public override double GetDefaultPrimaryImageAspectRatio()
        {
            return 0;
        }

        public Guid FindSeriesId()
        {
            return SeriesId;
        }

        public override bool CanDownload()
        {
            return IsFileProtocol;
        }

        public override UnratedItem GetBlockUnratedType()
        {
            return UnratedItem.Book;
        }
    }
}
