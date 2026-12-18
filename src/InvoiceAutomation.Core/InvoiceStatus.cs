namespace InvoiceAutomation.Core;

/// <summary>
/// The status stored on an invoice row. The names match the CSV file exactly.
/// </summary>
public enum InvoiceStatus
{
    Open,
    Paid,
    Cancelled
}
