namespace InvoiceAutomation.Core;

/// <summary>
/// One invoice line from billed.csv or paid.csv.
/// </summary>
public sealed record InvoiceRow(
    string InvoiceId,
    string CustomerId,
    decimal Amount,
    DateOnly InvoiceDate,
    InvoiceStatus Status);
