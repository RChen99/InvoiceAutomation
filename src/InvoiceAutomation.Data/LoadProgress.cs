using InvoiceAutomation.Core;

namespace InvoiceAutomation.Data;

/// <summary>
/// How far a file load has gotten. Callers can cancel after they see this.
/// </summary>
public readonly record struct LoadProgress(InvoiceFile File, int ValidRows);

public sealed record LoadResult(int BilledRows, int PaidRows, int RejectedRows);
