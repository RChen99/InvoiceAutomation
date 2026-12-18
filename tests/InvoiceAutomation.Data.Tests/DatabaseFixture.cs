using InvoiceAutomation.Data;

namespace InvoiceAutomation.Data.Tests;

public sealed class DatabaseFixture : IAsyncLifetime
{
    public InvoiceDatabase Database { get; private set; } = null!;

    public RunStore Runs { get; private set; } = null!;

    public RunPipeline Pipeline { get; private set; } = null!;

    public CaptureLogger<RunPipeline> Logger { get; } = new();

    public async Task InitializeAsync()
    {
        Database = new InvoiceDatabase(SqlSettings.LocalDevConnectionString);
        await Database.EnsureCreatedAsync(CancellationToken.None);
        Runs = new RunStore(Database);
        var loader = new InvoiceLoader(Database);
        var comparer = new InvoiceComparer(Database);
        Pipeline = new RunPipeline(Runs, loader, comparer, Logger);
    }

    public Task DisposeAsync() => Task.CompletedTask;
}

[CollectionDefinition("database", DisableParallelization = true)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>;
