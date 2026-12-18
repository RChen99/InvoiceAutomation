using InvoiceAutomation.Core;
using InvoiceAutomation.Core.Csv;

namespace InvoiceAutomation.Generator.Tests;

/// <summary>
/// Checks the generated files without trusting the generator's own list.
/// It reads the CSVs and reports anything that does not match the answer key.
/// </summary>
internal static class FileOracle
{
    public static List<string> FindProblems(string directory)
    {
        var problems = new List<string>();
        var billed = LoadInvoices(Path.Combine(directory, InvoiceGenerator.BilledFileName), InvoiceFile.Billed, problems);
        var paid = LoadInvoices(Path.Combine(directory, InvoiceGenerator.PaidFileName), InvoiceFile.Paid, problems);
        var answers = LoadAnswers(Path.Combine(directory, InvoiceGenerator.AnswerKeyFileName), problems);

        var invoiceIds = new HashSet<string>(billed.Keys);
        invoiceIds.UnionWith(paid.Keys);
        invoiceIds.UnionWith(answers.Keys);

        foreach (var invoiceId in invoiceIds.Order())
        {
            billed.TryGetValue(invoiceId, out var billedRows);
            paid.TryGetValue(invoiceId, out var paidRows);
            answers.TryGetValue(invoiceId, out var answer);
            billedRows ??= [];
            paidRows ??= [];

            var actualTypes = Describe(billedRows, paidRows);
            if (answer is null)
            {
                if (actualTypes.Count > 0)
                {
                    problems.Add($"{invoiceId} differs in the files but is not in the answer key: {string.Join(", ", actualTypes)}.");
                }

                continue;
            }

            if (actualTypes.Count != 1 || actualTypes[0] != answer.ErrorType)
            {
                var found = actualTypes.Count == 0 ? "no difference" : string.Join(", ", actualTypes);
                problems.Add($"{invoiceId} answer key says {answer.ErrorType} but the files show {found}.");
            }

            CheckSnapshot(invoiceId, answer, billedRows, paidRows, problems);
        }

        return problems;
    }

    private static List<MismatchType> Describe(List<InvoiceRow> billed, List<InvoiceRow> paid)
    {
        var types = new List<MismatchType>();
        if (billed.Count == 0 && paid.Count == 0)
        {
            return types;
        }

        if (billed.Count == 0)
        {
            types.Add(MismatchType.MissingFromBilled);
            return types;
        }

        if (paid.Count == 0)
        {
            types.Add(MismatchType.MissingFromPaid);
            return types;
        }

        if (billed.Count > 1 || paid.Count > 1)
        {
            types.Add(MismatchType.DuplicateId);
        }

        if (!Same(billed, paid, row => row.CustomerId))
        {
            types.Add(MismatchType.DifferentCustomer);
        }

        if (!Same(billed, paid, row => row.Amount))
        {
            types.Add(MismatchType.DifferentAmount);
        }

        if (!Same(billed, paid, row => row.InvoiceDate))
        {
            types.Add(MismatchType.DifferentDate);
        }

        if (!Same(billed, paid, row => row.Status))
        {
            types.Add(MismatchType.DifferentStatus);
        }

        return types;
    }

    private static bool Same<T>(List<InvoiceRow> billed, List<InvoiceRow> paid, Func<InvoiceRow, T> select)
        where T : notnull
    {
        var billedValues = billed.Select(select).Distinct().ToList();
        var paidValues = paid.Select(select).Distinct().ToList();
        return billedValues.Count == 1 && paidValues.Count == 1 && billedValues[0].Equals(paidValues[0]);
    }

    private static void CheckSnapshot(
        string invoiceId,
        PlantedError answer,
        List<InvoiceRow> billed,
        List<InvoiceRow> paid,
        List<string> problems)
    {
        if (answer.ErrorType == MismatchType.DuplicateId)
        {
            if (answer.DuplicateIn == InvoiceFile.Billed && (billed.Count != 2 || paid.Count != 1))
            {
                problems.Add($"{invoiceId} should be duplicated in billed only.");
            }

            if (answer.DuplicateIn == InvoiceFile.Paid && (paid.Count != 2 || billed.Count != 1))
            {
                problems.Add($"{invoiceId} should be duplicated in paid only.");
            }
        }

        CompareSide(invoiceId, "billed", billed, answer.BilledCustomerId, answer.BilledAmount, answer.BilledDate, answer.BilledStatus, problems);
        CompareSide(invoiceId, "paid", paid, answer.PaidCustomerId, answer.PaidAmount, answer.PaidDate, answer.PaidStatus, problems);
    }

    private static void CompareSide(
        string invoiceId,
        string side,
        List<InvoiceRow> rows,
        string? customerId,
        decimal? amount,
        DateOnly? date,
        InvoiceStatus? status,
        List<string> problems)
    {
        if (rows.Count == 0)
        {
            if (customerId is not null || amount is not null || date is not null || status is not null)
            {
                problems.Add($"{invoiceId} answer key has {side} values, but that file has no row.");
            }

            return;
        }

        var row = rows[0];
        if (row.CustomerId != customerId || row.Amount != amount || row.InvoiceDate != date || row.Status != status)
        {
            problems.Add($"{invoiceId} answer key {side} values do not match the file.");
        }

        if (rows.Any(other => other != row))
        {
            problems.Add($"{invoiceId} has different copies in {side}, so more than one error was planted.");
        }
    }

    private static Dictionary<string, List<InvoiceRow>> LoadInvoices(string path, InvoiceFile file, List<string> problems)
    {
        var grouped = new Dictionary<string, List<InvoiceRow>>();
        foreach (var result in InvoiceCsv.ReadInvoices(path, file))
        {
            if (result.Reason is not null || result.Row is null)
            {
                problems.Add($"{file} line {result.LineNumber} could not be read: {result.Reason}");
                continue;
            }

            if (!grouped.TryGetValue(result.Row.InvoiceId, out var rows))
            {
                rows = [];
                grouped[result.Row.InvoiceId] = rows;
            }

            rows.Add(result.Row);
        }

        return grouped;
    }

    private static Dictionary<string, PlantedError> LoadAnswers(string path, List<string> problems)
    {
        var answers = new Dictionary<string, PlantedError>();
        foreach (var error in InvoiceCsv.ReadAnswerKey(path))
        {
            if (!answers.TryAdd(error.InvoiceId, error))
            {
                problems.Add($"{error.InvoiceId} is listed more than once in the answer key.");
            }
        }

        return answers;
    }
}
