using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Mime;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Api.Helpers.AudioBooks;

/// <summary>
/// Delivers an audiobook which consists of several files as one file.
/// </summary>
public sealed class AudioBookFileResult : ActionResult
{
    private readonly IReadOnlyList<string> _paths;
    private readonly string _name;

    private AudioBookFileResult(IReadOnlyList<string> paths, string name)
    {
        _paths = paths;
        _name = name;
    }

    /// <summary>
    /// Determines whether the files of an audiobook can be joined without converting them.
    /// </summary>
    /// <param name="paths">The files of the audiobook.</param>
    /// <returns><c>true</c> if the files can be joined.</returns>
    public static bool CanJoin(IEnumerable<string> paths)
        => paths.All(i => Path.GetExtension(i.AsSpan()).Equals(".mp3", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Creates the result for an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="setFileName">Whether the browser should save the file.</param>
    /// <returns>The result, or <c>null</c> if the item only has one file.</returns>
    public static ActionResult? Create(BaseItem item, bool setFileName)
    {
        if (item is not AudioBook { AdditionalParts.Length: > 0 } book)
        {
            return null;
        }

        var paths = book.AdditionalParts.Prepend(book.Path).ToList();
        if (!CanJoin(paths))
        {
            return new AudioBookFileResult(paths, book.Name);
        }

        var result = new FileStreamResult(new JoinedMp3Stream(paths, book.HasPartRunTimes ? book.PartRunTimeTicks : []), "audio/mpeg")
        {
            EnableRangeProcessing = true
        };

        if (setFileName)
        {
            result.FileDownloadName = GetFileName(book.Name, ".mp3");
        }

        return result;
    }

    /// <inheritdoc />
    public override async Task ExecuteResultAsync(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var response = context.HttpContext.Response;
        response.ContentType = MediaTypeNames.Application.Zip;
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(GetFileName(_name, ".zip"));
        response.Headers.ContentDisposition = disposition.ToString();
        if (Microsoft.AspNetCore.Http.HttpMethods.IsHead(context.HttpContext.Request.Method))
        {
            return;
        }

        var cancellationToken = context.HttpContext.RequestAborted;
        context.HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        if (context.HttpContext.Features.Get<IHttpBodyControlFeature>() is { } bodyControl)
        {
            // ZipArchive writes the few bytes after each entry synchronously
            bodyControl.AllowSynchronousIO = true;
        }

        var archive = await ZipArchive.CreateAsync(response.Body, ZipArchiveMode.Create, true, null, cancellationToken).ConfigureAwait(false);
        await using (archive.ConfigureAwait(false))
        {
            for (var i = 0; i < _paths.Count; i++)
            {
                // The files of different discs can have the same name
                var entry = archive.CreateEntry($"{i + 1:000} - {Path.GetFileName(_paths[i])}", CompressionLevel.NoCompression);
                var target = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
                await using (target.ConfigureAwait(false))
                {
                    var source = File.OpenRead(_paths[i]);
                    await using (source.ConfigureAwait(false))
                    {
                        await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }
    }

    private static string GetFileName(string name, string extension)
        => string.Join('_', name.Split(Path.GetInvalidFileNameChars())).Replace("\"", string.Empty, StringComparison.Ordinal) + extension;
}
