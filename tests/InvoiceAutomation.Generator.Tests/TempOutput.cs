namespace InvoiceAutomation.Generator.Tests;

internal sealed class TempOutput : IDisposable
{
    public TempOutput()
    {
        Path = Directory.CreateTempSubdirectory("invoice-automation-").FullName;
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
