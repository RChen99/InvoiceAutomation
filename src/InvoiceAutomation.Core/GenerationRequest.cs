namespace InvoiceAutomation.Core;

/// <summary>
/// What the test-data generator needs: how many records, how many mistakes, and the random seed.
/// </summary>
public sealed class GenerationRequest
{
    public GenerationRequest(int rowCount, int errorCount, int seed)
    {
        if (rowCount < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rowCount),
                rowCount,
                "Row count cannot be negative.");
        }

        if (errorCount < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(errorCount),
                errorCount,
                "Error count cannot be negative.");
        }

        if (errorCount > rowCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(errorCount),
                errorCount,
                "Error count cannot be greater than row count, because each record can have at most one planted error.");
        }

        RowCount = rowCount;
        ErrorCount = errorCount;
        Seed = seed;
    }

    public int RowCount { get; }

    public int ErrorCount { get; }

    public int Seed { get; }
}
