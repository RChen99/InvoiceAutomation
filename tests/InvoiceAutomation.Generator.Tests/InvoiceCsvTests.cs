using InvoiceAutomation.Core;
using InvoiceAutomation.Core.Csv;

namespace InvoiceAutomation.Generator.Tests;

public class InvoiceCsvTests
{
    [Fact]
    public void RoundTripsAFieldThatContainsACommaAndAQuote()
    {
        var line = CsvFields.Format("INV1", "Smith, \"A\"", "10.00", "2024-01-02", "Open");
        var fields = CsvFields.Parse(line);

        Assert.Equal(["INV1", "Smith, \"A\"", "10.00", "2024-01-02", "Open"], fields);
    }

    [Fact]
    public void ReadsAValidInvoiceLine()
    {
        var result = InvoiceCsv.ParseInvoiceLine(
            InvoiceFile.Billed,
            2,
            "INV00000001,C000123,15.50,2024-03-09,Paid");

        Assert.Null(result.Reason);
        Assert.Equal(new InvoiceRow("INV00000001", "C000123", 15.50m, new DateOnly(2024, 3, 9), InvoiceStatus.Paid), result.Row);
    }

    [Theory]
    [InlineData("only,three,columns", "Expected 5 columns")]
    [InlineData(",C000123,15.50,2024-03-09,Paid", "InvoiceId is empty")]
    [InlineData("INV1,,15.50,2024-03-09,Paid", "CustomerId is empty")]
    [InlineData("INV1,C000123,abc,2024-03-09,Paid", "not a number")]
    [InlineData("INV1,C000123,-1.00,2024-03-09,Paid", "cannot be negative")]
    [InlineData("INV1,C000123,15.50,03/09/2024,Paid", "yyyy-MM-dd")]
    [InlineData("INV1,C000123,15.50,2024-03-09,Settled", "Open, Paid, or Cancelled")]
    [InlineData("INV1,C000123,15.50,2024-03-09,\"Paid", "quoted value was not closed")]
    public void RejectsAnUnreadableLine(string line, string reasonPart)
    {
        var result = InvoiceCsv.ParseInvoiceLine(InvoiceFile.Paid, 4, line);

        Assert.Null(result.Row);
        Assert.Equal(4, result.LineNumber);
        Assert.Contains(reasonPart, result.Reason);
    }

    [Fact]
    public void SkipsBlankLines_AndKeepsGoingAfterABadLine()
    {
        using var directory = new TempOutput();
        var path = Path.Combine(directory.Path, "sample.csv");
        File.WriteAllText(
            path,
            InvoiceCsv.InvoiceHeader + "\n" +
            "\n" +
            "INV1,C000001,10.00,2024-01-01,Open\n" +
            "bad\n" +
            "INV2,C000002,12.00,2024-01-02,Cancelled\n");

        var results = InvoiceCsv.ReadInvoices(path, InvoiceFile.Billed).ToList();

        Assert.Equal(3, results.Count);
        Assert.Equal("INV1", results[0].Row!.InvoiceId);
        Assert.Contains("Expected 5 columns", results[1].Reason);
        Assert.Equal(4, results[1].LineNumber);
        Assert.Equal("INV2", results[2].Row!.InvoiceId);
    }

    [Fact]
    public void RejectsAFileWithTheWrongHeader()
    {
        using var directory = new TempOutput();
        var path = Path.Combine(directory.Path, "sample.csv");
        File.WriteAllText(path, "Name,Amount\nA,1\n");

        var error = Assert.Throws<InvalidDataException>(() => InvoiceCsv.ReadInvoices(path, InvoiceFile.Billed).ToList());
        Assert.Contains(InvoiceCsv.InvoiceHeader, error.Message);
    }
}
