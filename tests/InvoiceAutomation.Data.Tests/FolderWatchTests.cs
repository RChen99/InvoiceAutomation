using InvoiceAutomation.Core;
using InvoiceAutomation.Core.Csv;
using InvoiceAutomation.Data;
using InvoiceAutomation.Worker;

namespace InvoiceAutomation.Data.Tests;

[Collection("database")]
public sealed class FolderWatchTests
{
    private readonly DatabaseFixture _database;

    public FolderWatchTests(DatabaseFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task AFinishedPair_IsComparedAndMovedToProcessed()
    {
        using var root = new TempOutput();
        var incoming = Path.Combine(root.Path, "incoming");
        var processed = Path.Combine(root.Path, "processed");
        var failed = Path.Combine(root.Path, "failed");
        Directory.CreateDirectory(incoming);
        InvoiceGenerator.Generate(new GenerationRequest(40, 7, 6), incoming, "batch");

        var service = Watcher(incoming, processed, failed);
        await service.ProcessReadyPairsAsync(CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(incoming, "batch_billed.csv")));
        Assert.True(File.Exists(Path.Combine(processed, "batch_billed.csv")));
        Assert.True(File.Exists(Path.Combine(processed, "batch_paid.csv")));

        var run = (await _database.Runs.ListAsync(CancellationToken.None)).First(item => item.Name == "batch");
        Assert.Equal(RunStatus.Completed, run.Status);
        Assert.Equal(7, run.MismatchCount);
        Assert.Equal(processed, Path.GetDirectoryName(run.BilledPath));
    }

    [Fact]
    public async Task WaitsUntilBothFilesArePresent()
    {
        using var root = new TempOutput();
        var incoming = Path.Combine(root.Path, "incoming");
        Directory.CreateDirectory(incoming);
        var name = "half" + Guid.NewGuid().ToString("N")[..8];
        var billed = Path.Combine(incoming, name + "_billed.csv");
        await File.WriteAllTextAsync(billed, InvoiceCsv.InvoiceHeader + "\nINV1,C100,10.00,2024-01-01,Open\n");

        var service = Watcher(incoming, Path.Combine(root.Path, "processed"), Path.Combine(root.Path, "failed"));
        await service.ProcessReadyPairsAsync(CancellationToken.None);

        Assert.True(File.Exists(billed));
        Assert.DoesNotContain(await _database.Runs.ListAsync(CancellationToken.None), run => run.Name == name);

        await File.WriteAllTextAsync(
            Path.Combine(incoming, name + "_paid.csv"),
            InvoiceCsv.InvoiceHeader + "\n");
        await service.ProcessReadyPairsAsync(CancellationToken.None);

        var run = (await _database.Runs.ListAsync(CancellationToken.None)).First(item => item.Name == name);
        Assert.Equal(RunStatus.Completed, run.Status);
        Assert.Equal(1, run.MismatchCount);
    }

    [Fact]
    public async Task ABadFile_IsMovedToFailedAndLogged()
    {
        using var root = new TempOutput();
        var incoming = Path.Combine(root.Path, "incoming");
        var failed = Path.Combine(root.Path, "failed");
        Directory.CreateDirectory(incoming);
        await File.WriteAllTextAsync(Path.Combine(incoming, "broken_billed.csv"), "not,a,header\n");
        await File.WriteAllTextAsync(
            Path.Combine(incoming, "broken_paid.csv"),
            InvoiceCsv.InvoiceHeader + "\nINV1,C100,10.00,2024-01-01,Open\n");

        var logger = new CaptureLogger<FolderWatchService>();
        var service = Watcher(incoming, Path.Combine(root.Path, "processed"), failed, logger);
        await service.ProcessReadyPairsAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(failed, "broken_billed.csv")));
        var run = (await _database.Runs.ListAsync(CancellationToken.None)).First(item => item.Name == "broken");
        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Contains(InvoiceCsv.InvoiceHeader, run.ErrorMessage);
        Assert.Contains(_database.Logger.Messages, message => message.Contains(run.ErrorMessage!));
    }

    [Fact]
    public async Task AFileThatIsStillChanging_IsNotReady()
    {
        using var root = new TempOutput();
        var path = Path.Combine(root.Path, "partial.csv");
        await File.WriteAllTextAsync(path, "abc");
        var checking = FileStability.IsSettledAsync(path, TimeSpan.FromMilliseconds(300), CancellationToken.None);
        await Task.Delay(40);
        await File.AppendAllTextAsync(path, "more");

        Assert.False(await checking);
        Assert.True(await FileStability.IsSettledAsync(path, TimeSpan.FromMilliseconds(40), CancellationToken.None));
    }

    private FolderWatchService Watcher(
        string incoming,
        string processed,
        string failed,
        CaptureLogger<FolderWatchService>? logger = null)
    {
        return new FolderWatchService(
            _database.Database,
            _database.Runs,
            _database.Pipeline,
            new WatchSettings(incoming, processed, failed, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(30)),
            logger ?? new CaptureLogger<FolderWatchService>());
    }
}
