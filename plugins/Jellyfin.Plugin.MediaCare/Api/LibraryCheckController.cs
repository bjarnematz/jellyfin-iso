using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Jellyfin.Plugin.MediaCare.LibraryCheck;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.MediaCare.Api;

/// <summary>
/// The results of the library check.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("MediaCare/LibraryCheck")]
[Produces("application/json")]
public class LibraryCheckController : ControllerBase
{
    private readonly JsonStore<LibraryReport> _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryCheckController"/> class.
    /// </summary>
    /// <param name="store">The store of the results.</param>
    public LibraryCheckController(JsonStore<LibraryReport> store)
    {
        _store = store;
    }

    /// <summary>
    /// Gets the result of the last check.
    /// </summary>
    /// <returns>The report.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<LibraryReport> GetReport() => _store.Load();

    /// <summary>
    /// Hides a problem or shows it again.
    /// </summary>
    /// <param name="key">The key of the problem.</param>
    /// <param name="hidden">Whether the problem is hidden.</param>
    /// <returns>No content.</returns>
    [HttpPost("Hidden")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult SetHidden([FromQuery, Required] string key, [FromQuery] bool hidden = true)
    {
        _store.Update(report =>
        {
            var others = report.HiddenKeys.Where(k => !string.Equals(k, key, StringComparison.Ordinal));
            report.HiddenKeys = (hidden ? others.Append(key) : others).ToList();
        });
        return NoContent();
    }
}
