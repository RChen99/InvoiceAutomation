namespace InvoiceAutomation.Core;

/// <summary>
/// One way a billed row and a paid row can disagree.
/// The generator plants these. The comparison reports the same names.
/// </summary>
public enum MismatchType
{
    MissingFromBilled = 0,
    MissingFromPaid = 1,
    DuplicateId = 2,
    DifferentCustomer = 3,
    DifferentAmount = 4,
    DifferentDate = 5,
    DifferentStatus = 6
}
