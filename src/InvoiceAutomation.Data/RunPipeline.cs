using Microsoft.Extensions.Logging;

namespace InvoiceAutomation.Data;

/// <summary>
/// Loads one pair of files and compares them.
/// A rerun deletes that run's old rows first, so nothing is counted twice.
/// </summary>
public sealed class RunPipeline
{
    private readonly RunStore _runs;
    private readonly InvoiceLoader _loader;
    private readonly InvoiceComparer _comparer;
    private readonly ILogger<RunPipeline> _logger;

    public RunPipeline(RunStore runs, InvoiceLoader loader, InvoiceComparer comparer, ILogger<RunPipeline> logger)
    {
        _runs = runs;
        _loader = loader;
        _comparer = comparer;
        _logger = logger;
    }

    public async Task<RunRecord> ExecuteAsync(
        int runId,
        CancellationToken cancellationToken,
        Action<LoadProgress>? onProgress = null)
    {
        var run = await _runs.GetAsync(runId, cancellationToken)
            ?? throw new InvalidOperationException($"Run {runId} does not exist.");

        try
        {
            if (!File.Exists(run.BilledPath))
            {
                throw new FileNotFoundException($"The billed file was not found: {run.BilledPath}");
            }

            if (!File.Exists(run.PaidPath))
            {
                throw new FileNotFoundException($"The paid file was not found: {run.PaidPath}");
            }

            await _runs.ClearResultsAsync(runId, cancellationToken);
            _logger.LogInformation("Run {RunId} ({Name}) is loading {Billed} and {Paid}.", runId, run.Name, run.BilledPath, run.PaidPath);

            var counts = await _loader.LoadAsync(runId, run.BilledPath, run.PaidPath, cancellationToken, onProgress);
            await _runs.UpdateCountsAsync(runId, counts, RunStatus.Comparing, cancellationToken);
            _logger.LogInformation(
                "Run {RunId} loaded {BilledRows} billed rows and {PaidRows} paid rows. Rejected rows: {RejectedRows}.",
                runId,
                counts.BilledRows,
                counts.PaidRows,
                counts.RejectedRows);

            var mismatches = await _comparer.CompareAsync(runId, cancellationToken);
            await _runs.MarkCompletedAsync(runId, mismatches, cancellationToken);
            _logger.LogInformation("Run {RunId} ({Name}) finished with {MismatchCount} mismatches.", runId, run.Name, mismatches);
        }
        catch (Exception ex)
        {
            var message = ex is OperationCanceledException
                ? "The load was stopped before it finished."
                : ex.Message;
            _logger.LogError(ex, "Run {RunId} ({Name}) failed: {ErrorMessage}", runId, run.Name, message);
            await _runs.MarkFailedAsync(runId, message, CancellationToken.None);
        }

        return await _runs.GetAsync(runId, CancellationToken.None)
            ?? throw new InvalidOperationException($"Run {runId} disappeared before it could be read back.");
    }
}
