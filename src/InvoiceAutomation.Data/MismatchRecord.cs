using InvoiceAutomation.Core;

namespace InvoiceAutomation.Data;

public sealed record MismatchRecord(
    int MismatchId,
    int RunId,
    string InvoiceId,
    MismatchType MismatchType,
    string Reason,
    string? BilledCustomerId,
    string? PaidCustomerId,
    decimal? BilledAmount,
    decimal? PaidAmount,
    DateOnly? BilledDate,
    DateOnly? PaidDate,
    InvoiceStatus? BilledStatus,
    InvoiceStatus? PaidStatus,
    string? DuplicateIn,
    bool Reviewed,
    string? ReviewNote,
    DateTime? ReviewedAt);

public sealed record PagedMismatches(
    int Page,
    int PageSize,
    int Total,
    IReadOnlyList<MismatchRecord> Items);
