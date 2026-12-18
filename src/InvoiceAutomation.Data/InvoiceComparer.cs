using Microsoft.Data.SqlClient;

namespace InvoiceAutomation.Data;

/// <summary>
/// Finds every invoice that does not match, using SQL joins on InvoiceId.
/// </summary>
public sealed class InvoiceComparer
{
    private readonly InvoiceDatabase _database;

    public InvoiceComparer(InvoiceDatabase database)
    {
        _database = database;
    }

    public async Task<int> CompareAsync(int runId, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.Transaction = (SqlTransaction)transaction;
        command.CommandTimeout = 0;
        command.CommandText = CompareSql;
        command.Parameters.AddWithValue("@RunId", runId);
        await command.ExecuteNonQueryAsync(cancellationToken);

        await using var count = connection.CreateCommand();
        count.Transaction = (SqlTransaction)transaction;
        count.CommandText = "SELECT COUNT(*) FROM Mismatches WHERE RunId = @RunId;";
        count.Parameters.AddWithValue("@RunId", runId);
        var mismatches = (int)(await count.ExecuteScalarAsync(cancellationToken) ?? 0);
        await transaction.CommitAsync(cancellationToken);
        return mismatches;
    }

    private const string CompareSql = """
        IF OBJECT_ID('tempdb..#Billed') IS NOT NULL DROP TABLE #Billed;
        IF OBJECT_ID('tempdb..#Paid') IS NOT NULL DROP TABLE #Paid;

        SELECT
            InvoiceId,
            COUNT(*) AS Cnt,
            MIN(CustomerId) AS CustomerMin,
            MAX(CustomerId) AS CustomerMax,
            MIN(Amount) AS AmountMin,
            MAX(Amount) AS AmountMax,
            MIN(InvoiceDate) AS DateMin,
            MAX(InvoiceDate) AS DateMax,
            MIN(Status) AS StatusMin,
            MAX(Status) AS StatusMax
        INTO #Billed
        FROM BilledRecords
        WHERE RunId = @RunId
        GROUP BY InvoiceId;

        SELECT
            InvoiceId,
            COUNT(*) AS Cnt,
            MIN(CustomerId) AS CustomerMin,
            MAX(CustomerId) AS CustomerMax,
            MIN(Amount) AS AmountMin,
            MAX(Amount) AS AmountMax,
            MIN(InvoiceDate) AS DateMin,
            MAX(InvoiceDate) AS DateMax,
            MIN(Status) AS StatusMin,
            MAX(Status) AS StatusMax
        INTO #Paid
        FROM PaidRecords
        WHERE RunId = @RunId
        GROUP BY InvoiceId;

        INSERT INTO Mismatches (
            RunId, InvoiceId, MismatchType, Reason,
            BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
            BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn)
        SELECT
            @RunId, p.InvoiceId, N'MissingFromBilled',
            N'Invoice ' + p.InvoiceId + N' is in the paid file and missing from the billed file.',
            NULL, p.CustomerMin, NULL, p.AmountMin, NULL, p.DateMin, NULL, p.StatusMin, NULL
        FROM #Paid p
        LEFT JOIN #Billed b ON b.InvoiceId = p.InvoiceId
        WHERE b.InvoiceId IS NULL;

        INSERT INTO Mismatches (
            RunId, InvoiceId, MismatchType, Reason,
            BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
            BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn)
        SELECT
            @RunId, b.InvoiceId, N'MissingFromPaid',
            N'Invoice ' + b.InvoiceId + N' is in the billed file and missing from the paid file.',
            b.CustomerMin, NULL, b.AmountMin, NULL, b.DateMin, NULL, b.StatusMin, NULL, NULL
        FROM #Billed b
        LEFT JOIN #Paid p ON p.InvoiceId = b.InvoiceId
        WHERE p.InvoiceId IS NULL;

        INSERT INTO Mismatches (
            RunId, InvoiceId, MismatchType, Reason,
            BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
            BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn)
        SELECT
            @RunId, b.InvoiceId, N'DuplicateId',
            N'Invoice ' + b.InvoiceId + N' appears ' + CONVERT(nvarchar(20), b.Cnt)
                + N' times in billed and ' + CONVERT(nvarchar(20), p.Cnt) + N' times in paid.',
            b.CustomerMin, p.CustomerMin, b.AmountMin, p.AmountMin, b.DateMin, p.DateMin, b.StatusMin, p.StatusMin,
            CASE
                WHEN b.Cnt > 1 AND p.Cnt > 1 THEN N'Both'
                WHEN b.Cnt > 1 THEN N'Billed'
                ELSE N'Paid'
            END
        FROM #Billed b
        INNER JOIN #Paid p ON p.InvoiceId = b.InvoiceId
        WHERE b.Cnt > 1 OR p.Cnt > 1;

        INSERT INTO Mismatches (
            RunId, InvoiceId, MismatchType, Reason,
            BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
            BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn)
        SELECT
            @RunId, b.InvoiceId, N'DifferentCustomer',
            N'Customer does not match. Billed is ' + b.CustomerMin + N' and paid is ' + p.CustomerMin + N'.',
            b.CustomerMin, p.CustomerMin, b.AmountMin, p.AmountMin, b.DateMin, p.DateMin, b.StatusMin, p.StatusMin, NULL
        FROM #Billed b
        INNER JOIN #Paid p ON p.InvoiceId = b.InvoiceId
        WHERE b.CustomerMin <> p.CustomerMin
           OR b.CustomerMax <> b.CustomerMin
           OR p.CustomerMax <> p.CustomerMin;

        INSERT INTO Mismatches (
            RunId, InvoiceId, MismatchType, Reason,
            BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
            BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn)
        SELECT
            @RunId, b.InvoiceId, N'DifferentAmount',
            N'Amount does not match. Billed is ' + CONVERT(varchar(40), b.AmountMin)
                + N' and paid is ' + CONVERT(varchar(40), p.AmountMin) + N'.',
            b.CustomerMin, p.CustomerMin, b.AmountMin, p.AmountMin, b.DateMin, p.DateMin, b.StatusMin, p.StatusMin, NULL
        FROM #Billed b
        INNER JOIN #Paid p ON p.InvoiceId = b.InvoiceId
        WHERE b.AmountMin <> p.AmountMin
           OR b.AmountMax <> b.AmountMin
           OR p.AmountMax <> p.AmountMin;

        INSERT INTO Mismatches (
            RunId, InvoiceId, MismatchType, Reason,
            BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
            BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn)
        SELECT
            @RunId, b.InvoiceId, N'DifferentDate',
            N'Invoice date does not match. Billed is ' + CONVERT(varchar(10), b.DateMin, 23)
                + N' and paid is ' + CONVERT(varchar(10), p.DateMin, 23) + N'.',
            b.CustomerMin, p.CustomerMin, b.AmountMin, p.AmountMin, b.DateMin, p.DateMin, b.StatusMin, p.StatusMin, NULL
        FROM #Billed b
        INNER JOIN #Paid p ON p.InvoiceId = b.InvoiceId
        WHERE b.DateMin <> p.DateMin
           OR b.DateMax <> b.DateMin
           OR p.DateMax <> p.DateMin;

        INSERT INTO Mismatches (
            RunId, InvoiceId, MismatchType, Reason,
            BilledCustomerId, PaidCustomerId, BilledAmount, PaidAmount,
            BilledDate, PaidDate, BilledStatus, PaidStatus, DuplicateIn)
        SELECT
            @RunId, b.InvoiceId, N'DifferentStatus',
            N'Status does not match. Billed is ' + b.StatusMin + N' and paid is ' + p.StatusMin + N'.',
            b.CustomerMin, p.CustomerMin, b.AmountMin, p.AmountMin, b.DateMin, p.DateMin, b.StatusMin, p.StatusMin, NULL
        FROM #Billed b
        INNER JOIN #Paid p ON p.InvoiceId = b.InvoiceId
        WHERE b.StatusMin <> p.StatusMin
           OR b.StatusMax <> b.StatusMin
           OR p.StatusMax <> p.StatusMin;
        """;
}
