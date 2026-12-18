using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace InvoiceAutomation.Data;

/// <summary>
/// Opens SQL Server and creates the database tables the first time they are needed.
/// </summary>
public sealed class InvoiceDatabase
{
    private readonly string _connectionString;
    private readonly string _databaseName;

    public InvoiceDatabase(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
        {
            throw new InvalidOperationException("The SQL connection string needs a Database name.");
        }

        if (!Regex.IsMatch(builder.InitialCatalog, "^[A-Za-z0-9_]+$"))
        {
            throw new InvalidOperationException(
                "The database name can only contain letters, numbers, and underscores.");
        }

        _connectionString = builder.ConnectionString;
        _databaseName = builder.InitialCatalog;
    }

    public string ConnectionString => _connectionString;

    public async Task EnsureCreatedAsync(CancellationToken cancellationToken)
    {
        var master = new SqlConnectionStringBuilder(_connectionString)
        {
            InitialCatalog = "master"
        };

        await using (var connection = new SqlConnection(master.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = $"""
                IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name = @Name)
                    CREATE DATABASE [{_databaseName}];
                """;
            command.Parameters.AddWithValue("@Name", _databaseName);
            try
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (SqlException ex) when (ex.Number == 1801)
            {
                // Another start created the database at the same time.
            }
        }

        await using var database = await OpenAsync(cancellationToken);
        await using var tables = database.CreateCommand();
        tables.CommandText = ReadSchema();
        tables.CommandTimeout = 0;
        await tables.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static string ReadSchema()
    {
        var assembly = typeof(InvoiceDatabase).Assembly;
        var name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith("Schema.sql", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("The database schema file is missing from the program.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
