using InvoiceAutomation.Core;
using InvoiceAutomation.Core.Csv;
using InvoiceAutomation.Data;

namespace InvoiceAutomation.Data.Tests;

[Collection("database")]
public sealed class ComparisonTests
{
    private readonly DatabaseFixture _database;

    public ComparisonTests(DatabaseFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task MissingFromBilled_IsFlaggedWithThePaidValues()
    {
        var mismatch = await OneMismatch(null, "INV1,C100,10.00,2024-01-01,Open");

        Assert.Equal(MismatchType.MissingFromBilled, mismatch.MismatchType);
        Assert.Null(mismatch.BilledAmount);
        Assert.Equal(10.00m, mismatch.PaidAmount);
        Assert.Contains("missing from the billed file", mismatch.Reason);
    }

    [Fact]
    public async Task MissingFromPaid_IsFlaggedWithTheBilledValues()
    {
        var mismatch = await OneMismatch("INV1,C100,10.00,2024-01-01,Open", null);

        Assert.Equal(MismatchType.MissingFromPaid, mismatch.MismatchType);
        Assert.Equal("C100", mismatch.BilledCustomerId);
        Assert.Null(mismatch.PaidCustomerId);
        Assert.Contains("missing from the paid file", mismatch.Reason);
    }

    [Fact]
    public async Task DuplicateId_IsFlaggedWithoutAFieldMismatch()
    {
        var results = await Compare(
            """
            INV1,C100,10.00,2024-01-01,Open
            INV1,C100,10.00,2024-01-01,Open
            """,
            "INV1,C100,10.00,2024-01-01,Open");

        var mismatch = Assert.Single(results);
        Assert.Equal(MismatchType.DuplicateId, mismatch.MismatchType);
        Assert.Equal("Billed", mismatch.DuplicateIn);
        Assert.Contains("2 times in billed", mismatch.Reason);
    }

    [Fact]
    public async Task DifferentCustomer_ShowsBothCustomers()
    {
        var mismatch = await OneMismatch(
            "INV1,C100,10.00,2024-01-01,Open",
            "INV1,C999,10.00,2024-01-01,Open");

        Assert.Equal(MismatchType.DifferentCustomer, mismatch.MismatchType);
        Assert.Equal("C100", mismatch.BilledCustomerId);
        Assert.Equal("C999", mismatch.PaidCustomerId);
    }

    [Fact]
    public async Task DifferentAmount_ShowsBothAmounts()
    {
        var mismatch = await OneMismatch(
            "INV1,C100,10.00,2024-01-01,Open",
            "INV1,C100,12.50,2024-01-01,Open");

        Assert.Equal(MismatchType.DifferentAmount, mismatch.MismatchType);
        Assert.Equal(10.00m, mismatch.BilledAmount);
        Assert.Equal(12.50m, mismatch.PaidAmount);
        Assert.Contains("10.00", mismatch.Reason);
        Assert.Contains("12.50", mismatch.Reason);
    }

    [Fact]
    public async Task DifferentDate_ShowsBothDates()
    {
        var mismatch = await OneMismatch(
            "INV1,C100,10.00,2024-01-01,Open",
            "INV1,C100,10.00,2024-02-02,Open");

        Assert.Equal(MismatchType.DifferentDate, mismatch.MismatchType);
        Assert.Equal(new DateOnly(2024, 1, 1), mismatch.BilledDate);
        Assert.Equal(new DateOnly(2024, 2, 2), mismatch.PaidDate);
    }

    [Fact]
    public async Task DifferentStatus_ShowsBothStatuses()
    {
        var mismatch = await OneMismatch(
            "INV1,C100,10.00,2024-01-01,Open",
            "INV1,C100,10.00,2024-01-01,Cancelled");

        Assert.Equal(MismatchType.DifferentStatus, mismatch.MismatchType);
        Assert.Equal(InvoiceStatus.Open, mismatch.BilledStatus);
        Assert.Equal(InvoiceStatus.Cancelled, mismatch.PaidStatus);
    }

    [Fact]
    public async Task UnreadableRows_AreSavedAndTheRestAreCompared()
    {
        var mismatches = await Compare(
            """
            INV1,C100,10.00,2024-01-01,Open
            this is not an invoice
            INV2,C100,8.00,2024-01-02,Paid
            """,
            """
            INV1,C100,10.00,2024-01-01,Open
            INV2,C100,9.00,2024-01-02,Paid
            """);

        var mismatch = Assert.Single(mismatches);
        Assert.Equal("INV2", mismatch.InvoiceId);
        Assert.Equal(MismatchType.DifferentAmount, mismatch.MismatchType);
        var run = await _database.Runs.GetAsync(mismatch.RunId, CancellationToken.None);
        Assert.Equal(1, run!.RejectedRowCount);
        var rejected = await _database.Runs.ListRejectedAsync(mismatch.RunId, CancellationToken.None);
        var bad = Assert.Single(rejected);
        Assert.Equal(3, bad.LineNumber);
        Assert.Contains("Expected 5 columns", bad.Reason);
    }

    [Fact]
    public async Task OneMillionRows_FindsThePlantedErrorsAndNothingElse()
    {
        using var directory = new TempOutput();
        var generate = System.Diagnostics.Stopwatch.StartNew();
        InvoiceGenerator.Generate(new GenerationRequest(1_000_000, 500, 42), directory.Path, "million");
        generate.Stop();

        var compare = System.Diagnostics.Stopwatch.StartNew();
        var run = await RunPair(directory.Path, "million");
        compare.Stop();

        Assert.Equal(RunStatus.Completed, run.Status);
        Assert.Null(run.ErrorMessage);
        Assert.Equal(500, run.MismatchCount);
        Assert.Equal(ExpectedKeys(directory.Path, "million"), await ActualKeys(run.RunId));
        Console.WriteLine($"MILLION_GENERATE_MS={generate.ElapsedMilliseconds}");
        Console.WriteLine($"MILLION_COMPARE_MS={compare.ElapsedMilliseconds}");
        Console.WriteLine($"MILLION_TOTAL_MS={generate.ElapsedMilliseconds + compare.ElapsedMilliseconds}");
    }

    [Fact]
    public async Task GeneratedFiles_MatchTheAnswerKeyAndNothingElse()
    {
        using var directory = new TempOutput();
        const int rows = 300;
        const int errors = 42;
        InvoiceGenerator.Generate(new GenerationRequest(rows, errors, 11), directory.Path, "check");
        var run = await RunPair(directory.Path, "check");

        Assert.Equal(RunStatus.Completed, run.Status);
        Assert.Equal(errors, run.MismatchCount);
        Assert.Equal(ExpectedKeys(directory.Path, "check"), await ActualKeys(run.RunId));
    }

    [Fact]
    public async Task StoppingMidLoad_ThenRerunning_MatchesACleanRun()
    {
        using var directory = new TempOutput();
        InvoiceGenerator.Generate(new GenerationRequest(2_000, 20, 4), directory.Path, "stop");
        var runId = await _database.Runs.CreateAsync(
            "stop",
            Path.Combine(directory.Path, "stop_billed.csv"),
            Path.Combine(directory.Path, "stop_paid.csv"),
            CancellationToken.None);

        using var cancel = new CancellationTokenSource();
        var stopped = await _database.Pipeline.ExecuteAsync(
            runId,
            cancel.Token,
            progress =>
            {
                if (progress.ValidRows == 25)
                {
                    cancel.Cancel();
                }
            });

        Assert.Equal(RunStatus.Failed, stopped.Status);
        Assert.Equal("The load was stopped before it finished.", stopped.ErrorMessage);
        Assert.Contains(_database.Logger.Messages, message => message.Contains("stopped before it finished"));

        var rerun = await _database.Pipeline.ExecuteAsync(runId, CancellationToken.None);
        Assert.Equal(RunStatus.Completed, rerun.Status);
        Assert.Null(rerun.ErrorMessage);
        Assert.Equal(ExpectedKeys(directory.Path, "stop"), await ActualKeys(runId));
        Assert.Equal(20, rerun.MismatchCount);
    }

    [Fact]
    public async Task Rerun_DoesNotCountTheSameMismatchTwice()
    {
        using var directory = new TempOutput();
        InvoiceGenerator.Generate(new GenerationRequest(30, 7, 2), directory.Path, "again");
        var first = await RunPair(directory.Path, "again");
        var second = await _database.Pipeline.ExecuteAsync(first.RunId, CancellationToken.None);

        Assert.Equal(first.MismatchCount, second.MismatchCount);
        Assert.Equal(7, second.MismatchCount);
        Assert.Equal(await ActualKeys(first.RunId), ExpectedKeys(directory.Path, "again"));
    }

    [Fact]
    public async Task ABadHeader_FailsTheRunWithAClearMessage()
    {
        using var directory = new TempOutput();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "bad_billed.csv"), "Nope\n");
        await File.WriteAllTextAsync(
            Path.Combine(directory.Path, "bad_paid.csv"),
            InvoiceCsv.InvoiceHeader + "\nINV1,C100,10.00,2024-01-01,Open\n");
        var runId = await _database.Runs.CreateAsync(
            "bad",
            Path.Combine(directory.Path, "bad_billed.csv"),
            Path.Combine(directory.Path, "bad_paid.csv"),
            CancellationToken.None);

        var run = await _database.Pipeline.ExecuteAsync(runId, CancellationToken.None);

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Contains(InvoiceCsv.InvoiceHeader, run.ErrorMessage);
        Assert.Contains(_database.Logger.Messages, message => message.Contains(run.ErrorMessage!));
    }

    private async Task<MismatchRecord> OneMismatch(string? billedLine, string? paidLine)
    {
        var mismatches = await Compare(billedLine, paidLine);
        return Assert.Single(mismatches);
    }

    private async Task<IReadOnlyList<MismatchRecord>> Compare(string? billedBody, string? paidBody)
    {
        using var directory = new TempOutput();
        await WriteInvoice(directory.Path, "case_billed.csv", billedBody);
        await WriteInvoice(directory.Path, "case_paid.csv", paidBody);
        var run = await RunPair(directory.Path, "case");
        Assert.Equal(RunStatus.Completed, run.Status);
        return await _database.Runs.ListAllMismatchesAsync(run.RunId, CancellationToken.None);
    }

    private async Task<RunRecord> RunPair(string directory, string name)
    {
        var runId = await _database.Runs.CreateAsync(
            name,
            Path.Combine(directory, name + "_billed.csv"),
            Path.Combine(directory, name + "_paid.csv"),
            CancellationToken.None);
        return await _database.Pipeline.ExecuteAsync(runId, CancellationToken.None);
    }

    private static async Task WriteInvoice(string directory, string fileName, string? body)
    {
        var text = InvoiceCsv.InvoiceHeader + "\n";
        if (!string.IsNullOrWhiteSpace(body))
        {
            text += body.Trim() + "\n";
        }

        await File.WriteAllTextAsync(Path.Combine(directory, fileName), text);
    }

    private async Task<List<(string InvoiceId, MismatchType Type)>> ActualKeys(int runId)
    {
        var mismatches = await _database.Runs.ListAllMismatchesAsync(runId, CancellationToken.None);
        return mismatches
            .Select(mismatch => (mismatch.InvoiceId, mismatch.MismatchType))
            .OrderBy(item => item.InvoiceId)
            .ThenBy(item => item.MismatchType)
            .ToList();
    }

    private static List<(string InvoiceId, MismatchType Type)> ExpectedKeys(string directory, string name)
    {
        return InvoiceCsv.ReadAnswerKey(Path.Combine(directory, name + "_answer_key.csv"))
            .Select(error => (error.InvoiceId, error.ErrorType))
            .OrderBy(item => item.InvoiceId)
            .ThenBy(item => item.ErrorType)
            .ToList();
    }

    }
