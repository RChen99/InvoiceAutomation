using InvoiceAutomation.Data;

namespace InvoiceAutomation.Worker;

/// <summary>
/// Watches the Incoming folder for name_billed.csv and name_paid.csv.
/// </summary>
public sealed class FolderWatchService : BackgroundService
{
    private readonly InvoiceDatabase _database;
    private readonly RunStore _runs;
    private readonly RunPipeline _pipeline;
    private readonly WatchSettings _settings;
    private readonly ILogger<FolderWatchService> _logger;
    private readonly HashSet<string> _busy = new(StringComparer.OrdinalIgnoreCase);

    public FolderWatchService(
        InvoiceDatabase database,
        RunStore runs,
        RunPipeline pipeline,
        WatchSettings settings,
        ILogger<FolderWatchService> logger)
    {
        _database = database;
        _runs = runs;
        _pipeline = pipeline;
        _settings = settings;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _database.EnsureCreatedAsync(stoppingToken);
        await _runs.MarkStuckRunsFailedAsync(stoppingToken);
        Directory.CreateDirectory(_settings.Incoming);
        Directory.CreateDirectory(_settings.Processed);
        Directory.CreateDirectory(_settings.Failed);
        _logger.LogInformation("Watching {Incoming} for billed and paid file pairs.", _settings.Incoming);

        while (!stoppingToken.IsCancellationRequested)
        {
            await ProcessReadyPairsAsync(stoppingToken);
            await Task.Delay(_settings.PollInterval, stoppingToken);
        }
    }

    public async Task ProcessReadyPairsAsync(CancellationToken cancellationToken)
    {
        foreach (var pair in FilePairs.Find(_settings.Incoming))
        {
            if (!_busy.Add(pair.Name))
            {
                continue;
            }

            try
            {
                if (!await FileStability.IsSettledAsync(pair.BilledPath, _settings.SettleDelay, cancellationToken)
                    || !await FileStability.IsSettledAsync(pair.PaidPath, _settings.SettleDelay, cancellationToken))
                {
                    _logger.LogInformation("Waiting for {Name} to finish copying.", pair.Name);
                    continue;
                }

                var runId = await _runs.CreateAsync(pair.Name, pair.BilledPath, pair.PaidPath, cancellationToken);
                var run = await _pipeline.ExecuteAsync(runId, cancellationToken);
                var destination = run.Status == RunStatus.Completed ? _settings.Processed : _settings.Failed;
                if (File.Exists(pair.BilledPath) && File.Exists(pair.PaidPath))
                {
                    var moved = FileMover.MovePair(pair, destination);
                    await _runs.UpdatePathsAsync(runId, moved.BilledPath, moved.PaidPath, CancellationToken.None);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not start a run for {Name}: {ErrorMessage}", pair.Name, ex.Message);
            }
            finally
            {
                _busy.Remove(pair.Name);
            }
        }
    }
}
