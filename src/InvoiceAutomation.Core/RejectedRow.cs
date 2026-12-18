namespace InvoiceAutomation.Core;

/// <summary>
/// A CSV line that could not be read. The line number matches a text editor (the header is line 1).
/// </summary>
public sealed record RejectedRow(
    InvoiceFile File,
    int LineNumber,
    string RawLine,
    string Reason);
