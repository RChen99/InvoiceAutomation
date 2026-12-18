using System.Text.RegularExpressions;
using InvoiceAutomation.Core.Csv;

namespace InvoiceAutomation.Core;

/// <summary>
/// Builds billed.csv, paid.csv, and answer_key.csv.
/// The same row count, error count, and seed always produce the same files.
/// Each record is given at most one planted error.
/// </summary>
public static class InvoiceGenerator
{
    public const string BilledFileName = "billed.csv";
    public const string PaidFileName = "paid.csv";
    public const string AnswerKeyFileName = "answer_key.csv";

    public static string BilledFile(string? pairName) => Named(pairName, BilledFileName);

    public static string PaidFile(string? pairName) => Named(pairName, PaidFileName);

    public static string AnswerKeyFile(string? pairName) => Named(pairName, AnswerKeyFileName);

    public static IReadOnlyList<PlantedError> Generate(
        GenerationRequest request,
        string outputDirectory,
        string? pairName = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        Directory.CreateDirectory(outputDirectory);

        var billedPath = Path.Combine(outputDirectory, BilledFile(pairName));
        var paidPath = Path.Combine(outputDirectory, PaidFile(pairName));
        var answerPath = Path.Combine(outputDirectory, AnswerKeyFile(pairName));
        var plannedByRow = ChooseErrors(request);
        var planted = new List<PlantedError>(request.ErrorCount);

        using (var billed = InvoiceCsv.OpenWriter(billedPath))
        using (var paid = InvoiceCsv.OpenWriter(paidPath))
        using (var answer = InvoiceCsv.OpenWriter(answerPath))
        {
            billed.WriteLine(InvoiceCsv.InvoiceHeader);
            paid.WriteLine(InvoiceCsv.InvoiceHeader);
            answer.WriteLine(InvoiceCsv.AnswerKeyHeader);

            for (var index = 0; index < request.RowCount; index++)
            {
                var row = CreateRow(request.Seed, index);
                if (!plannedByRow.TryGetValue(index, out var planned))
                {
                    billed.WriteLine(InvoiceCsv.FormatInvoice(row));
                    paid.WriteLine(InvoiceCsv.FormatInvoice(row));
                    continue;
                }

                var error = WritePlantedError(billed, paid, row, planned);
                planted.Add(error);
                answer.WriteLine(InvoiceCsv.FormatAnswer(error));
            }
        }

        return planted;
    }

    /// <summary>
    /// Picks which rows get an error. Row numbers are shuffled with the seed,
    /// then the first errorCount rows are used. Error types repeat in a fixed
    /// cycle so every type appears once we have at least seven errors.
    /// </summary>
    private static Dictionary<int, PlannedError> ChooseErrors(GenerationRequest request)
    {
        var chosen = new Dictionary<int, PlannedError>(request.ErrorCount);
        if (request.ErrorCount == 0)
        {
            return chosen;
        }

        var random = new Random(Mix(request.Seed, rowIndex: 0, stream: 0));
        var rowNumbers = new int[request.RowCount];
        for (var i = 0; i < rowNumbers.Length; i++)
        {
            rowNumbers[i] = i;
        }

        for (var i = 0; i < request.ErrorCount; i++)
        {
            var swapWith = random.Next(i, request.RowCount);
            (rowNumbers[i], rowNumbers[swapWith]) = (rowNumbers[swapWith], rowNumbers[i]);

            var type = (MismatchType)(i % 7);
            var duplicateIn = i % 2 == 0 ? InvoiceFile.Billed : InvoiceFile.Paid;
            chosen[rowNumbers[i]] = new PlannedError(type, duplicateIn);
        }

        return chosen;
    }

    /// <summary>
    /// Builds one clean invoice. The random numbers for this row depend only on
    /// the seed and the row number, so we can write the file from top to bottom
    /// without remembering earlier rows.
    /// </summary>
    private static InvoiceRow CreateRow(int seed, int index)
    {
        var random = new Random(Mix(seed, index, stream: 1));
        var customerNumber = random.Next(1, 10_001);
        var cents = random.Next(1, 1_000_000_01);
        var amount = cents / 100m;
        var dayOffset = random.Next(0, 365 * 5);
        var status = (InvoiceStatus)random.Next(0, 3);

        return new InvoiceRow(
            $"INV{index + 1:D8}",
            $"C{customerNumber:D6}",
            amount,
            new DateOnly(2020, 1, 1).AddDays(dayOffset),
            status);
    }

    private static PlantedError WritePlantedError(
        StreamWriter billed,
        StreamWriter paid,
        InvoiceRow row,
        PlannedError planned)
    {
        switch (planned.Type)
        {
            case MismatchType.MissingFromBilled:
                paid.WriteLine(InvoiceCsv.FormatInvoice(row));
                return PlantedError.FromSides(row.InvoiceId, planned.Type, null, billed: null, paid: row);

            case MismatchType.MissingFromPaid:
                billed.WriteLine(InvoiceCsv.FormatInvoice(row));
                return PlantedError.FromSides(row.InvoiceId, planned.Type, null, billed: row, paid: null);

            case MismatchType.DuplicateId:
                billed.WriteLine(InvoiceCsv.FormatInvoice(row));
                paid.WriteLine(InvoiceCsv.FormatInvoice(row));
                var extraFile = planned.DuplicateIn == InvoiceFile.Billed ? billed : paid;
                extraFile.WriteLine(InvoiceCsv.FormatInvoice(row));
                return PlantedError.FromSides(row.InvoiceId, planned.Type, planned.DuplicateIn, row, row);

            case MismatchType.DifferentCustomer:
            {
                var changed = row with { CustomerId = row.CustomerId + "X" };
                return WriteChanged(billed, paid, row, changed, planned.Type);
            }

            case MismatchType.DifferentAmount:
            {
                var changed = row with { Amount = row.Amount + 1.00m };
                return WriteChanged(billed, paid, row, changed, planned.Type);
            }

            case MismatchType.DifferentDate:
            {
                var changed = row with { InvoiceDate = row.InvoiceDate.AddDays(1) };
                return WriteChanged(billed, paid, row, changed, planned.Type);
            }

            case MismatchType.DifferentStatus:
            {
                var changed = row with { Status = NextStatus(row.Status) };
                return WriteChanged(billed, paid, row, changed, planned.Type);
            }

            default:
                throw new InvalidOperationException($"Unknown planted error type {planned.Type}.");
        }
    }

    private static PlantedError WriteChanged(
        StreamWriter billed,
        StreamWriter paid,
        InvoiceRow original,
        InvoiceRow changed,
        MismatchType type)
    {
        billed.WriteLine(InvoiceCsv.FormatInvoice(original));
        paid.WriteLine(InvoiceCsv.FormatInvoice(changed));
        return PlantedError.FromSides(original.InvoiceId, type, null, original, changed);
    }

    private static InvoiceStatus NextStatus(InvoiceStatus status)
    {
        return status switch
        {
            InvoiceStatus.Open => InvoiceStatus.Paid,
            InvoiceStatus.Paid => InvoiceStatus.Cancelled,
            InvoiceStatus.Cancelled => InvoiceStatus.Open,
            _ => throw new InvalidOperationException($"Unknown status {status}.")
        };
    }

    /// <summary>
    /// Mixes the seed with a row number so each row has its own stable random sequence.
    /// </summary>
    private static int Mix(int seed, int rowIndex, int stream)
    {
        unchecked
        {
            uint value = (uint)seed;
            value ^= (uint)(rowIndex + 1) * 0x9E3779B9u;
            value *= 0x85EBCA6Bu;
            value ^= (uint)(stream + 1) * 0xC2B2AE35u;
            value ^= value >> 16;
            value *= 0x27D4EB2Fu;
            value ^= value >> 15;
            return (int)value;
        }
    }

    private static string Named(string? pairName, string defaultFileName)
    {
        if (string.IsNullOrWhiteSpace(pairName))
        {
            return defaultFileName;
        }

        if (!Regex.IsMatch(pairName, "^[A-Za-z0-9_-]+$"))
        {
            throw new ArgumentException(
                "The name can only contain letters, numbers, dashes, and underscores.");
        }

        return pairName + "_" + defaultFileName;
    }

    private readonly record struct PlannedError(MismatchType Type, InvoiceFile DuplicateIn);
}
