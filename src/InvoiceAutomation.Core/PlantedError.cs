namespace InvoiceAutomation.Core;

/// <summary>
/// One deliberate mistake written into the test files.
/// The answer key has one of these per mistake, and a record never has more than one.
/// </summary>
public sealed record PlantedError(
    string InvoiceId,
    MismatchType ErrorType,
    InvoiceFile? DuplicateIn,
    string? BilledCustomerId,
    string? PaidCustomerId,
    decimal? BilledAmount,
    decimal? PaidAmount,
    DateOnly? BilledDate,
    DateOnly? PaidDate,
    InvoiceStatus? BilledStatus,
    InvoiceStatus? PaidStatus)
{
    public static PlantedError FromSides(
        string invoiceId,
        MismatchType errorType,
        InvoiceFile? duplicateIn,
        InvoiceRow? billed,
        InvoiceRow? paid)
    {
        return new PlantedError(
            invoiceId,
            errorType,
            duplicateIn,
            billed?.CustomerId,
            paid?.CustomerId,
            billed?.Amount,
            paid?.Amount,
            billed?.InvoiceDate,
            paid?.InvoiceDate,
            billed?.Status,
            paid?.Status);
    }
}
