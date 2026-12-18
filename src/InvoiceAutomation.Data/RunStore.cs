using System.Globalization;
using InvoiceAutomation.Core;
using InvoiceAutomation.Core.Csv;
using Microsoft.Data.SqlClient;

namespace InvoiceAutomation.Data;

public sealed class RunStore
{
    private readonly InvoiceDatabase _database;

    public RunStore(InvoiceDatabase database)
    {
        _database = database;
    }

    public async Task<int> CreateAsync(string name, string billedPath, string paidPath, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Runs (Name, Status, BilledPath, PaidPath, StartedAt)
            OUTPUT INSERTED.RunId
            VALUES (@Name, @Status, @BilledPath, @PaidPath, SYSUTCDATETIME());
            """;
        command.Parameters.AddWithValue("@Name", name);
        command.Parameters.AddWithValue("@Status", RunStatus.Loading);
        command.Parameters.AddWithValue("@BilledPath", billedPath);
        command.Parameters.AddWithValue("@PaidPath", paidPath);
        return (int)(await command.ExecuteScalarAsync(cancellationToken) ?? 0);
    }

    public async Task<RunRecord?> GetAsync(int runId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = SelectRun + " WHERE RunId = @RunId;";
        command.Parameters.AddWithValue("@RunId", runId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadRun(reader) : null;
    }

    public async Task<IReadOnlyList<RunRecord>> ListAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = SelectRun + " ORDER BY RunId DESC;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var runs = new List<RunRecord>();
        while (await reader.ReadAsync(cancellationToken))
        {
            runs.Add(ReadRun(reader));
        }

        return runs;
    }

    public async Task ClearResultsAsync(int runId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 0;
        command.CommandText = """
            DELETE FROM Mismatches WHERE RunId = @RunId;
            DELETE FROM RejectedRows WHERE RunId = @RunId;
            DELETE FROM BilledRecords WHERE RunId = @RunId;
            DELETE FROM PaidRecords WHERE RunId = @RunId;
            UPDATE Runs
            SET Status = @Status,
                FinishedAt = NULL,
                BilledRowCount = 0,
                PaidRowCount = 0,
                RejectedRowCount = 0,
                MismatchCount = 0,
                ErrorMessage = NULL,
                StartedAt = SYSUTCDATETIME()
            WHERE RunId = @RunId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@Status", RunStatus.Loading);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateCountsAsync(int runId, LoadResult counts, string status, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Runs
            SET BilledRowCount = @Billed,
                PaidRowCount = @Paid,
                RejectedRowCount = @Rejected,
                Status = @Status
            WHERE RunId = @RunId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@Billed", counts.BilledRows);
        command.Parameters.AddWithValue("@Paid", counts.PaidRows);
        command.Parameters.AddWithValue("@Rejected", counts.RejectedRows);
        command.Parameters.AddWithValue("@Status", status);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task MarkCompletedAsync(int runId, int mismatchCount, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Runs
            SET Status = @Status,
                MismatchCount = @MismatchCount,
                FinishedAt = SYSUTCDATETIME(),
                ErrorMessage = NULL
            WHERE RunId = @RunId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@Status", RunStatus.Completed);
        command.Parameters.AddWithValue("@MismatchCount", mismatchCount);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(int runId, string errorMessage, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Runs
            SET Status = @Status,
                FinishedAt = SYSUTCDATETIME(),
                ErrorMessage = @ErrorMessage,
                MismatchCount = (SELECT COUNT(*) FROM Mismatches WHERE RunId = @RunId)
            WHERE RunId = @RunId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@Status", RunStatus.Failed);
        command.Parameters.AddWithValue("@ErrorMessage", Trim(errorMessage, 2000));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task MarkStuckRunsFailedAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Runs
            SET Status = @Failed,
                FinishedAt = SYSUTCDATETIME(),
                ErrorMessage = N'The worker stopped before this run finished.'
            WHERE Status IN (@Loading, @Comparing);
            """;
        command.Parameters.AddWithValue("@Failed", RunStatus.Failed);
        command.Parameters.AddWithValue("@Loading", RunStatus.Loading);
        command.Parameters.AddWithValue("@Comparing", RunStatus.Comparing);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdatePathsAsync(int runId, string billedPath, string paidPath, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Runs
            SET BilledPath = @BilledPath, PaidPath = @PaidPath
            WHERE RunId = @RunId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@BilledPath", billedPath);
        command.Parameters.AddWithValue("@PaidPath", paidPath);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<PagedMismatches> ListMismatchesAsync(
        int runId,
        int page,
        int pageSize,
        MismatchType? type,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var offset = (page - 1) * pageSize;

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var count = connection.CreateCommand();
        count.CommandText = """
            SELECT COUNT(*)
            FROM Mismatches
            WHERE RunId = @RunId AND (@Type IS NULL OR MismatchType = @Type);
            """;
        count.Parameters.AddWithValue("@RunId", runId);
        count.Parameters.AddWithValue("@Type", type?.ToString() ?? (object)DBNull.Value);
        var total = (int)(await count.ExecuteScalarAsync(cancellationToken) ?? 0);

        await using var command = connection.CreateCommand();
        command.CommandText = SelectMismatch + """
             WHERE RunId = @RunId AND (@Type IS NULL OR MismatchType = @Type)
             ORDER BY MismatchId
             OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@Type", type?.ToString() ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("@Offset", offset);
        command.Parameters.AddWithValue("@PageSize", pageSize);

        var items = new List<MismatchRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadMismatch(reader));
        }

        return new PagedMismatches(page, pageSize, total, items);
    }

    public async Task<IReadOnlyList<MismatchRecord>> ListAllMismatchesAsync(int runId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = SelectMismatch + " WHERE RunId = @RunId ORDER BY MismatchId;";
        command.Parameters.AddWithValue("@RunId", runId);
        var items = new List<MismatchRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadMismatch(reader));
        }

        return items;
    }

    public async Task<MismatchRecord?> ReviewAsync(int runId, int mismatchId, string note, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Mismatches
            SET Reviewed = 1,
                ReviewNote = @Note,
                ReviewedAt = SYSUTCDATETIME()
            WHERE RunId = @RunId AND MismatchId = @MismatchId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@MismatchId", mismatchId);
        command.Parameters.AddWithValue("@Note", Trim(note, 1000));
        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            return null;
        }

        await using var read = connection.CreateCommand();
        read.CommandText = SelectMismatch + " WHERE RunId = @RunId AND MismatchId = @MismatchId;";
        read.Parameters.AddWithValue("@RunId", runId);
        read.Parameters.AddWithValue("@MismatchId", mismatchId);
        await using var reader = await read.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadMismatch(reader) : null;
    }

    public async Task WriteMismatchesCsvAsync(
        int runId,
        MismatchType? type,
        Stream destination,
        CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = SelectMismatch + """
             WHERE RunId = @RunId AND (@Type IS NULL OR MismatchType = @Type)
             ORDER BY MismatchId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        command.Parameters.AddWithValue("@Type", type?.ToString() ?? (object)DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await using var writer = new StreamWriter(destination, new System.Text.UTF8Encoding(false), leaveOpen: true);
        writer.NewLine = "\n";
        await writer.WriteLineAsync(MismatchCsv.Header);
        while (await reader.ReadAsync(cancellationToken))
        {
            await writer.WriteLineAsync(MismatchCsv.Format(ReadMismatch(reader)));
        }

        await writer.FlushAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RejectedRow>> ListRejectedAsync(int runId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT FileSide, LineNumber, RawLine, Reason
            FROM RejectedRows
            WHERE RunId = @RunId
            ORDER BY RejectedRowId;
            """;
        command.Parameters.AddWithValue("@RunId", runId);
        var rows = new List<RejectedRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new RejectedRow(
                Enum.Parse<InvoiceFile>(reader.GetString(0)),
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetString(3)));
        }

        return rows;
    }

    public async Task DeleteAsync(int runId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 0;
        command.CommandText = "DELETE FROM Runs WHERE RunId = @RunId;";
        command.Parameters.AddWithValue("@RunId", runId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private const string SelectRun = """
        SELECT RunId, Name, Status, BilledPath, PaidPath, StartedAt, FinishedAt,
               BilledRowCount, PaidRowCount, RejectedRowCount, MismatchCount, ErrorMessage
        FROM Runs
        """;

    private const string SelectMismatch = """
        SELECT MismatchId, RunId, InvoiceId, MismatchType, Reason,
               BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
               BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn,
               Reviewed, ReviewNote, ReviewedAt
        FROM Mismatches
        """;

    private static RunRecord ReadRun(SqlDataReader reader)
    {
        return new RunRecord(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetDateTime(5),
            reader.IsDBNull(6) ? null : reader.GetDateTime(6),
            reader.GetInt32(7),
            reader.GetInt32(8),
            reader.GetInt32(9),
            reader.GetInt32(10),
            reader.IsDBNull(11) ? null : reader.GetString(11));
    }

    private static MismatchRecord ReadMismatch(SqlDataReader reader)
    {
        return new MismatchRecord(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetString(2),
            Enum.Parse<MismatchType>(reader.GetString(3)),
            reader.GetString(4),
            OptionalString(reader, 5),
            OptionalString(reader, 6),
            reader.IsDBNull(7) ? null : reader.GetDecimal(7),
            reader.IsDBNull(8) ? null : reader.GetDecimal(8),
            reader.IsDBNull(9) ? null : DateOnly.FromDateTime(reader.GetDateTime(9)),
            reader.IsDBNull(10) ? null : DateOnly.FromDateTime(reader.GetDateTime(10)),
            OptionalStatus(reader, 11),
            OptionalStatus(reader, 12),
            OptionalString(reader, 13),
            reader.GetBoolean(14),
            OptionalString(reader, 15),
            reader.IsDBNull(16) ? null : reader.GetDateTime(16));
    }

    private static string? OptionalString(SqlDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static InvoiceStatus? OptionalStatus(SqlDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        return Enum.Parse<InvoiceStatus>(reader.GetString(ordinal));
    }

    private static string Trim(string value, int max)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}

public static class MismatchCsv
{
    public const string Header =
        "InvoiceId,MismatchType,Reason,BilledCustomerId,PaidCustomerId,BilledAmount,PaidAmount,BilledDate,PaidDate,BilledStatus,PaidStatus,DuplicateIn,Reviewed,ReviewNote";

    public static string Format(MismatchRecord mismatch)
    {
        return CsvFields.Format(
            mismatch.InvoiceId,
            mismatch.MismatchType.ToString(),
            mismatch.Reason,
            mismatch.BilledCustomerId,
            mismatch.PaidCustomerId,
            mismatch.BilledAmount?.ToString("0.00", CultureInfo.InvariantCulture),
            mismatch.PaidAmount?.ToString("0.00", CultureInfo.InvariantCulture),
            mismatch.BilledDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            mismatch.PaidDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            mismatch.BilledStatus?.ToString(),
            mismatch.PaidStatus?.ToString(),
            mismatch.DuplicateIn,
            mismatch.Reviewed ? "yes" : "no",
            mismatch.ReviewNote);
    }
}
