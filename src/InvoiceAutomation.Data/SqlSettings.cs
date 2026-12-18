using Microsoft.Extensions.Configuration;

namespace InvoiceAutomation.Data;

public static class SqlSettings
{
    public const string LocalDevConnectionString =
        "Server=127.0.0.1,1433;Database=InvoiceAutomation;User Id=sa;Password=Inv0ice_Dev_Pass1;TrustServerCertificate=True;Encrypt=True;Connect Timeout=60";

    public static string GetConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("InvoiceDb");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        var fromEnvironment = Environment.GetEnvironmentVariable("INVOICE_SQL_CONNECTION");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return fromEnvironment;
        }

        throw new InvalidOperationException(
            "Set ConnectionStrings:InvoiceDb or the INVOICE_SQL_CONNECTION environment variable.");
    }
}
