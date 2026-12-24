using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MediaCare.LibraryCheck;

/// <summary>
/// Checks the library regularly.
/// </summary>
public class LibraryCheckTask : IScheduledTask
{
    private readonly LibraryChecker _checker;
    private readonly JsonStore<LibraryReport> _store;
    private readonly ILogger<LibraryCheckTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryCheckTask"/> class.
    /// </summary>
    /// <param name="checker">The library checker.</param>
    /// <param name="store">The store of the results.</param>
    /// <param name="logger">The logger.</param>
    public LibraryCheckTask(LibraryChecker checker, JsonStore<LibraryReport> store, ILogger<LibraryCheckTask> logger)
    {
        _checker = checker;
        _store = store;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Bibliotheks-Check";

    /// <inheritdoc />
    public string Key => "MediaCareLibraryCheck";

    /// <inheritdoc />
    public string Description => "Sucht nach defekten, unvollständigen, unerkannten und doppelten Filmen und Folgen. Ändert nichts.";

    /// <inheritdoc />
    public string Category => "Medienpflege";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var (problems, count) = _checker.Check(Plugin.Instance!.Configuration.AudioLanguage, progress, cancellationToken);
        _store.Update(report =>
        {
            report.CheckedAt = DateTime.UtcNow;
            report.CheckedItems = count;
            report.Problems = problems;
        });
        _logger.LogInformation("Checked {Count} movies and episodes, found {ProblemCount} problems", count, problems.Count);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        =>
        [
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.DailyTrigger,
                TimeOfDayTicks = TimeSpan.FromHours(4).Ticks
            }
        ];
}
