using InvoiceAutomation.Core;
using InvoiceAutomation.Core.Csv;

namespace InvoiceAutomation.Generator.Tests;

public class InvoiceGeneratorTests
{
    [Fact]
    public void RejectsANegativeRowCount()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new GenerationRequest(-1, 0, 1));
        Assert.Contains("Row count cannot be negative", error.Message);
    }

    [Fact]
    public void RejectsANegativeErrorCount()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new GenerationRequest(10, -1, 1));
        Assert.Contains("Error count cannot be negative", error.Message);
    }

    [Fact]
    public void RejectsMoreErrorsThanRows()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new GenerationRequest(10, 11, 1));
        Assert.Contains("at most one planted error", error.Message);
    }

    [Fact]
    public void ZeroRows_WritesHeadersOnly()
    {
        using var directory = new TempOutput();
        var errors = Generate(directory.Path, rows: 0, errorCount: 0, seed: 1);

        Assert.Empty(errors);
        Assert.Equal(InvoiceCsv.InvoiceHeader, File.ReadAllText(BilledPath(directory.Path)).TrimEnd());
        Assert.Equal(InvoiceCsv.InvoiceHeader, File.ReadAllText(PaidPath(directory.Path)).TrimEnd());
        Assert.Equal(InvoiceCsv.AnswerKeyHeader, File.ReadAllText(AnswerPath(directory.Path)).TrimEnd());
    }

    [Fact]
    public void ZeroErrors_MakesTheTwoFilesIdentical()
    {
        using var directory = new TempOutput();
        Generate(directory.Path, rows: 40, errorCount: 0, seed: 9);

        Assert.Equal(
            File.ReadAllBytes(BilledPath(directory.Path)),
            File.ReadAllBytes(PaidPath(directory.Path)));
        Assert.Empty(InvoiceCsv.ReadAnswerKey(AnswerPath(directory.Path)));
        Assert.Empty(FileOracle.FindProblems(directory.Path));
    }

    [Fact]
    public void SameSeed_ProducesTheSameFiles()
    {
        using var first = new TempOutput();
        using var second = new TempOutput();
        Generate(first.Path, rows: 80, errorCount: 15, seed: 42);
        Generate(second.Path, rows: 80, errorCount: 15, seed: 42);

        Assert.Equal(File.ReadAllBytes(BilledPath(first.Path)), File.ReadAllBytes(BilledPath(second.Path)));
        Assert.Equal(File.ReadAllBytes(PaidPath(first.Path)), File.ReadAllBytes(PaidPath(second.Path)));
        Assert.Equal(File.ReadAllBytes(AnswerPath(first.Path)), File.ReadAllBytes(AnswerPath(second.Path)));
    }

    [Fact]
    public void DifferentSeed_ProducesDifferentFiles()
    {
        using var first = new TempOutput();
        using var second = new TempOutput();
        Generate(first.Path, rows: 40, errorCount: 8, seed: 1);
        Generate(second.Path, rows: 40, errorCount: 8, seed: 2);

        Assert.NotEqual(File.ReadAllBytes(BilledPath(first.Path)), File.ReadAllBytes(BilledPath(second.Path)));
    }

    [Fact]
    public void PlantsOneErrorPerRecord_AndNothingElse()
    {
        using var directory = new TempOutput();
        const int rows = 200;
        const int errorCount = 50;
        var planted = Generate(directory.Path, rows, errorCount, seed: 99);

        Assert.Equal(errorCount, planted.Count);
        Assert.Equal(planted.Count, planted.Select(error => error.InvoiceId).Distinct().Count());
        Assert.Equal(planted, InvoiceCsv.ReadAnswerKey(AnswerPath(directory.Path)));
        Assert.Empty(FileOracle.FindProblems(directory.Path));
    }

    [Theory]
    [InlineData(MismatchType.MissingFromBilled)]
    [InlineData(MismatchType.MissingFromPaid)]
    [InlineData(MismatchType.DuplicateId)]
    [InlineData(MismatchType.DifferentCustomer)]
    [InlineData(MismatchType.DifferentAmount)]
    [InlineData(MismatchType.DifferentDate)]
    [InlineData(MismatchType.DifferentStatus)]
    public void EachMismatchType_IsPlantedAndMatchesTheFiles(MismatchType type)
    {
        using var directory = new TempOutput();
        Generate(directory.Path, rows: 28, errorCount: 21, seed: 5);

        var matches = InvoiceCsv.ReadAnswerKey(AnswerPath(directory.Path))
            .Where(error => error.ErrorType == type)
            .ToList();

        Assert.Equal(3, matches.Count);
        Assert.Empty(FileOracle.FindProblems(directory.Path));
    }

    [Fact]
    public void RowCounts_FollowThePlantedMissingAndDuplicateRows()
    {
        using var directory = new TempOutput();
        const int rows = 100;
        var planted = Generate(directory.Path, rows, errorCount: 30, seed: 12);
        var billedCount = CountDataRows(BilledPath(directory.Path));
        var paidCount = CountDataRows(PaidPath(directory.Path));

        var expectedBilled = rows
            - planted.Count(error => error.ErrorType == MismatchType.MissingFromBilled)
            + planted.Count(error => error.ErrorType == MismatchType.DuplicateId && error.DuplicateIn == InvoiceFile.Billed);
        var expectedPaid = rows
            - planted.Count(error => error.ErrorType == MismatchType.MissingFromPaid)
            + planted.Count(error => error.ErrorType == MismatchType.DuplicateId && error.DuplicateIn == InvoiceFile.Paid);

        Assert.Equal(expectedBilled, billedCount);
        Assert.Equal(expectedPaid, paidCount);
    }

    [Fact]
    public void ASecondRun_ReplacesTheOldFiles()
    {
        using var directory = new TempOutput();
        Generate(directory.Path, rows: 10, errorCount: 0, seed: 1);
        Generate(directory.Path, rows: 3, errorCount: 1, seed: 2);

        var billedIds = InvoiceCsv.ReadInvoices(BilledPath(directory.Path), InvoiceFile.Billed)
            .Select(result => result.Row?.InvoiceId)
            .Where(id => id is not null)
            .ToList();
        var paidIds = InvoiceCsv.ReadInvoices(PaidPath(directory.Path), InvoiceFile.Paid)
            .Select(result => result.Row?.InvoiceId)
            .Where(id => id is not null)
            .ToList();

        Assert.DoesNotContain("INV00000010", billedIds);
        Assert.DoesNotContain("INV00000010", paidIds);
        Assert.Single(InvoiceCsv.ReadAnswerKey(AnswerPath(directory.Path)));
        Assert.Empty(FileOracle.FindProblems(directory.Path));
    }

    [Fact]
    public void NamedPair_WritesPrefixedFileNames()
    {
        using var directory = new TempOutput();
        InvoiceGenerator.Generate(new GenerationRequest(4, 2, 3), directory.Path, "april");

        Assert.True(File.Exists(Path.Combine(directory.Path, "april_billed.csv")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "april_paid.csv")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "april_answer_key.csv")));
        Assert.False(File.Exists(Path.Combine(directory.Path, "billed.csv")));
    }

    [Fact]
    public void TwentyThousandRows_StayConsistentWithTheAnswerKey()
    {
        using var directory = new TempOutput();
        var planted = Generate(directory.Path, rows: 20_000, errorCount: 500, seed: 123);
        Assert.Equal(500, planted.Count);
        Assert.Empty(FileOracle.FindProblems(directory.Path));
    }

    private static IReadOnlyList<PlantedError> Generate(string directory, int rows, int errorCount, int seed)
    {
        return InvoiceGenerator.Generate(new GenerationRequest(rows, errorCount, seed), directory);
    }

    private static string BilledPath(string directory) => Path.Combine(directory, InvoiceGenerator.BilledFileName);

    private static string PaidPath(string directory) => Path.Combine(directory, InvoiceGenerator.PaidFileName);

    private static string AnswerPath(string directory) => Path.Combine(directory, InvoiceGenerator.AnswerKeyFileName);

    private static int CountDataRows(string path)
    {
        return File.ReadLines(path).Count(line => line.Length > 0) - 1;
    }
}
