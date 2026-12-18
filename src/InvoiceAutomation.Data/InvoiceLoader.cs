using System.Data;
using InvoiceAutomation.Core;
using InvoiceAutomation.Core.Csv;
using Microsoft.Data.SqlClient;

namespace InvoiceAutomation.Data;

/// <summary>
/// Copies invoice rows into SQL Server in batches of 5,000.
/// A bad line is saved and skipped. The rest of the file still loads.
/// </summary>
public sealed class InvoiceLoader
{
    public const int BatchSize = 5_000;

    private readonly InvoiceDatabase _database;

    public InvoiceLoader(InvoiceDatabase database)
    {
        _database = database;
    }

    public async Task<LoadResult> LoadAsync(
        int runId,
        string billedPath,
        string paidPath,
        CancellationToken cancellationToken,
        Action<LoadProgress>? onProgress = null)
    {
        var billed = await LoadFileAsync(runId, billedPath, InvoiceFile.Billed, "BilledRecords", cancellationToken, onProgress);
        var paid = await LoadFileAsync(runId, paidPath, InvoiceFile.Paid, "PaidRecords", cancellationToken, onProgress);
        return new LoadResult(billed.ValidRows, paid.ValidRows, billed.RejectedRows + paid.RejectedRows);
    }

    private async Task<FileLoad> LoadFileAsync(
        int runId,
        string path,
        InvoiceFile file,
        string tableName,
        CancellationToken cancellationToken,
        Action<LoadProgress>? onProgress)
    {
        var rejected = new List<RejectedRow>();
        var valid = 0;
        var batch = NewBatch();

        await using var connection = await _database.OpenAsync(cancellationToken);
        foreach (var result in InvoiceCsv.ReadInvoices(path, file))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Reason is not null || result.Row is null)
            {
                rejected.Add(new RejectedRow(file, result.LineNumber, result.RawLine, result.Reason ?? "The line could not be read."));
                continue;
            }

            var dataRow = batch.NewRow();
            dataRow["RunId"] = runId;
            dataRow["LineNumber"] = result.LineNumber;
            dataRow["InvoiceId"] = result.Row.InvoiceId;
            dataRow["CustomerId"] = result.Row.CustomerId;
            dataRow["Amount"] = result.Row.Amount;
            dataRow["InvoiceDate"] = result.Row.InvoiceDate.ToDateTime(TimeOnly.MinValue);
            dataRow["Status"] = result.Row.Status.ToString();
            batch.Rows.Add(dataRow);
            valid++;
            onProgress?.Invoke(new LoadProgress(file, valid));
            cancellationToken.ThrowIfCancellationRequested();

            if (batch.Rows.Count >= BatchSize)
            {
                await WriteBatchAsync(connection, tableName, batch, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Rows.Count > 0)
        {
            await WriteBatchAsync(connection, tableName, batch, cancellationToken);
        }

        await InsertRejectedAsync(connection, runId, rejected, cancellationToken);
        return new FileLoad(valid, rejected.Count);
    }

    private static async Task WriteBatchAsync(
        SqlConnection connection,
        string tableName,
        DataTable batch,
        CancellationToken cancellationToken)
    {
        using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.TableLock, null)
        {
            DestinationTableName = tableName,
            BatchSize = BatchSize,
            BulkCopyTimeout = 0,
            EnableStreaming = true
        };
        foreach (DataColumn column in batch.Columns)
        {
            bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        }

        await bulk.WriteToServerAsync(batch, cancellationToken);
    }

    private static async Task InsertRejectedAsync(
        SqlConnection connection,
        int runId,
        List<RejectedRow> rejected,
        CancellationToken cancellationToken)
    {
        if (rejected.Count == 0)
        {
            return;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO RejectedRows (RunId, FileSide, LineNumber, RawLine, Reason)
            VALUES (@RunId, @FileSide, @LineNumber, @RawLine, @Reason);
            """;
        var run = command.Parameters.Add("@RunId", SqlDbType.Int);
        var side = command.Parameters.Add("@FileSide", SqlDbType.NVarChar, 10);
        var line = command.Parameters.Add("@LineNumber", SqlDbType.Int);
        var raw = command.Parameters.Add("@RawLine", SqlDbType.NVarChar, -1);
        var reason = command.Parameters.Add("@Reason", SqlDbType.NVarChar, 1000);
        run.Value = runId;

        foreach (var row in rejected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            side.Value = row.File.ToString();
            line.Value = row.LineNumber;
            raw.Value = row.RawLine;
            reason.Value = row.Reason.Length <= 1000 ? row.Reason : row.Reason[..1000];
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static DataTable NewBatch()
    {
        var table = new DataTable();
        table.Columns.Add("RunId", typeof(int));
        table.Columns.Add("LineNumber", typeof(int));
        table.Columns.Add("InvoiceId", typeof(string));
        table.Columns.Add("CustomerId", typeof(string));
        table.Columns.Add("Amount", typeof(decimal));
        table.Columns.Add("InvoiceDate", typeof(DateTime));
        table.Columns.Add("Status", typeof(string));
        return table;
    }

    private readonly record struct FileLoad(int ValidRows, int RejectedRows);
}
