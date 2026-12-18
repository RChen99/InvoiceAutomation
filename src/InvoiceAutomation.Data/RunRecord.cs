namespace InvoiceAutomation.Data;

public sealed record RunRecord(
    int RunId,
    string Name,
    string Status,
    string BilledPath,
    string PaidPath,
    DateTime StartedAt,
    DateTime? FinishedAt,
    int BilledRowCount,
    int PaidRowCount,
    int RejectedRowCount,
    int MismatchCount,
    string? ErrorMessage)
{
    public long? ElapsedMilliseconds =>
        FinishedAt is null ? null : (long)(FinishedAt.Value - StartedAt).TotalMilliseconds;
}
