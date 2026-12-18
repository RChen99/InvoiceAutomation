using System.Globalization;
using System.Text;

namespace InvoiceAutomation.Core.Csv;

/// <summary>
/// One data line from an invoice CSV, or the reason that line could not be used.
/// </summary>
public readonly record struct InvoiceReadResult(
    int LineNumber,
    string RawLine,
    InvoiceRow? Row,
    string? Reason);

/// <summary>
/// The column layout for billed.csv, paid.csv, and answer_key.csv.
/// </summary>
public static class InvoiceCsv
{
    public const string InvoiceHeader = "InvoiceId,CustomerId,Amount,InvoiceDate,Status";

    public const string AnswerKeyHeader =
        "InvoiceId,ErrorType,DuplicateIn,BilledCustomerId,PaidCustomerId,BilledAmount,PaidAmount,BilledDate,PaidDate,BilledStatus,PaidStatus";

    public static string FormatInvoice(InvoiceRow row)
    {
        return CsvFields.Format(
            row.InvoiceId,
            row.CustomerId,
            FormatAmount(row.Amount),
            FormatDate(row.InvoiceDate),
            row.Status.ToString());
    }

    public static string FormatAnswer(PlantedError error)
    {
        return CsvFields.Format(
            error.InvoiceId,
            error.ErrorType.ToString(),
            error.DuplicateIn?.ToString(),
            error.BilledCustomerId,
            error.PaidCustomerId,
            FormatOptionalAmount(error.BilledAmount),
            FormatOptionalAmount(error.PaidAmount),
            FormatOptionalDate(error.BilledDate),
            FormatOptionalDate(error.PaidDate),
            error.BilledStatus?.ToString(),
            error.PaidStatus?.ToString());
    }

    /// <summary>
    /// Reads an invoice file one line at a time. A bad line comes back with a reason.
    /// A wrong header stops the whole file, because the columns would not mean what we expect.
    /// </summary>
    public static IEnumerable<InvoiceReadResult> ReadInvoices(string path, InvoiceFile file)
    {
        using var reader = OpenReader(path);
        var header = reader.ReadLine();
        if (header is null)
        {
            throw new InvalidDataException($"The {file} file is empty: {path}");
        }

        if (header.TrimStart('\uFEFF') != InvoiceHeader)
        {
            throw new InvalidDataException(
                $"The {file} file header must be {InvoiceHeader}. The file was {path}.");
        }

        var lineNumber = 1;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            lineNumber++;
            if (line.Length == 0)
            {
                continue;
            }

            yield return ParseInvoiceLine(file, lineNumber, line);
        }
    }

    public static InvoiceReadResult ParseInvoiceLine(InvoiceFile file, int lineNumber, string line)
    {
        List<string> fields;
        try
        {
            fields = CsvFields.Parse(line);
        }
        catch (FormatException ex)
        {
            return new InvoiceReadResult(lineNumber, line, null, ex.Message);
        }

        if (fields.Count != 5)
        {
            return new InvoiceReadResult(
                lineNumber,
                line,
                null,
                $"Expected 5 columns but found {fields.Count}.");
        }

        var invoiceId = fields[0].Trim();
        var customerId = fields[1].Trim();
        var amountText = fields[2].Trim();
        var dateText = fields[3].Trim();
        var statusText = fields[4].Trim();

        if (invoiceId.Length == 0)
        {
            return Reject(lineNumber, line, "InvoiceId is empty.");
        }

        if (customerId.Length == 0)
        {
            return Reject(lineNumber, line, "CustomerId is empty.");
        }

        if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            return Reject(lineNumber, line, $"Amount '{amountText}' is not a number.");
        }

        if (amount < 0)
        {
            return Reject(lineNumber, line, "Amount cannot be negative.");
        }

        if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return Reject(lineNumber, line, $"InvoiceDate '{dateText}' must be yyyy-MM-dd.");
        }

        if (!Enum.TryParse<InvoiceStatus>(statusText, ignoreCase: false, out var status))
        {
            return Reject(lineNumber, line, $"Status '{statusText}' must be Open, Paid, or Cancelled.");
        }

        return new InvoiceReadResult(
            lineNumber,
            line,
            new InvoiceRow(invoiceId, customerId, amount, date, status),
            null);
    }

    public static IReadOnlyList<PlantedError> ReadAnswerKey(string path)
    {
        using var reader = OpenReader(path);
        var header = reader.ReadLine();
        if (header is null)
        {
            throw new InvalidDataException($"The answer key is empty: {path}");
        }

        if (header.TrimStart('\uFEFF') != AnswerKeyHeader)
        {
            throw new InvalidDataException($"The answer key header must be {AnswerKeyHeader}.");
        }

        var errors = new List<PlantedError>();
        var lineNumber = 1;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            lineNumber++;
            if (line.Length == 0)
            {
                continue;
            }

            errors.Add(ParseAnswerLine(lineNumber, line));
        }

        return errors;
    }

    public static StreamWriter OpenWriter(string path)
    {
        var writer = new StreamWriter(
            path,
            append: false,
            encoding: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 65_536);
        writer.NewLine = "\n";
        return writer;
    }

    private static StreamReader OpenReader(string path)
    {
        return new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
    }

    private static PlantedError ParseAnswerLine(int lineNumber, string line)
    {
        List<string> fields;
        try
        {
            fields = CsvFields.Parse(line);
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException($"Answer key line {lineNumber}: {ex.Message}");
        }

        if (fields.Count != 11)
        {
            throw new InvalidDataException(
                $"Answer key line {lineNumber}: expected 11 columns but found {fields.Count}.");
        }

        var invoiceId = fields[0].Trim();
        if (invoiceId.Length == 0)
        {
            throw new InvalidDataException($"Answer key line {lineNumber}: InvoiceId is empty.");
        }

        if (!Enum.TryParse<MismatchType>(fields[1].Trim(), ignoreCase: false, out var errorType))
        {
            throw new InvalidDataException(
                $"Answer key line {lineNumber}: ErrorType '{fields[1]}' is not a known mismatch.");
        }

        InvoiceFile? duplicateIn = null;
        var duplicateText = fields[2].Trim();
        if (duplicateText.Length > 0)
        {
            if (!Enum.TryParse<InvoiceFile>(duplicateText, ignoreCase: false, out var parsedFile))
            {
                throw new InvalidDataException(
                    $"Answer key line {lineNumber}: DuplicateIn '{duplicateText}' must be Billed or Paid.");
            }

            duplicateIn = parsedFile;
        }

        return new PlantedError(
            invoiceId,
            errorType,
            duplicateIn,
            EmptyToNull(fields[3]),
            EmptyToNull(fields[4]),
            ParseOptionalAmount(fields[5], lineNumber, "BilledAmount"),
            ParseOptionalAmount(fields[6], lineNumber, "PaidAmount"),
            ParseOptionalDate(fields[7], lineNumber, "BilledDate"),
            ParseOptionalDate(fields[8], lineNumber, "PaidDate"),
            ParseOptionalStatus(fields[9], lineNumber, "BilledStatus"),
            ParseOptionalStatus(fields[10], lineNumber, "PaidStatus"));
    }

    private static InvoiceReadResult Reject(int lineNumber, string line, string reason)
    {
        return new InvoiceReadResult(lineNumber, line, null, reason);
    }

    private static string? EmptyToNull(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private static decimal? ParseOptionalAmount(string text, int lineNumber, string column)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (!decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            throw new InvalidDataException($"Answer key line {lineNumber}: {column} '{trimmed}' is not a number.");
        }

        return amount;
    }

    private static DateOnly? ParseOptionalDate(string text, int lineNumber, string column)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (!DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new InvalidDataException(
                $"Answer key line {lineNumber}: {column} '{trimmed}' must be yyyy-MM-dd.");
        }

        return date;
    }

    private static InvoiceStatus? ParseOptionalStatus(string text, int lineNumber, string column)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (!Enum.TryParse<InvoiceStatus>(trimmed, ignoreCase: false, out var status))
        {
            throw new InvalidDataException(
                $"Answer key line {lineNumber}: {column} '{trimmed}' must be Open, Paid, or Cancelled.");
        }

        return status;
    }

    private static string FormatAmount(decimal amount)
    {
        return amount.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string FormatOptionalAmount(decimal? amount)
    {
        return amount is null ? "" : FormatAmount(amount.Value);
    }

    private static string FormatDate(DateOnly date)
    {
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string FormatOptionalDate(DateOnly? date)
    {
        return date is null ? "" : FormatDate(date.Value);
    }
}
