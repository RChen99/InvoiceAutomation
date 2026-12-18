namespace InvoiceAutomation.Data.Tests;

internal sealed class TempOutput : IDisposable
{
    public TempOutput()
    {
        Path = Directory.CreateTempSubdirectory("invoice-data-").FullName;
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
