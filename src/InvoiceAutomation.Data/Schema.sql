-- One row per comparison. Child tables are removed when the run is deleted.
IF OBJECT_ID(N'Runs', N'U') IS NULL
BEGIN
    CREATE TABLE Runs (
        RunId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Runs PRIMARY KEY,
        Name NVARCHAR(200) NOT NULL,
        Status NVARCHAR(20) NOT NULL,
        BilledPath NVARCHAR(500) NOT NULL,
        PaidPath NVARCHAR(500) NOT NULL,
        StartedAt DATETIME2 NOT NULL,
        FinishedAt DATETIME2 NULL,
        BilledRowCount INT NOT NULL CONSTRAINT DF_Runs_BilledRowCount DEFAULT 0,
        PaidRowCount INT NOT NULL CONSTRAINT DF_Runs_PaidRowCount DEFAULT 0,
        RejectedRowCount INT NOT NULL CONSTRAINT DF_Runs_RejectedRowCount DEFAULT 0,
        MismatchCount INT NOT NULL CONSTRAINT DF_Runs_MismatchCount DEFAULT 0,
        ErrorMessage NVARCHAR(2000) NULL
    );
END;

IF OBJECT_ID(N'BilledRecords', N'U') IS NULL
BEGIN
    CREATE TABLE BilledRecords (
        RecordId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BilledRecords PRIMARY KEY,
        RunId INT NOT NULL,
        LineNumber INT NOT NULL,
        InvoiceId NVARCHAR(100) COLLATE Latin1_General_BIN2 NOT NULL,
        CustomerId NVARCHAR(100) NOT NULL,
        Amount DECIMAL(18, 2) NOT NULL,
        InvoiceDate DATE NOT NULL,
        Status NVARCHAR(20) NOT NULL,
        CONSTRAINT FK_BilledRecords_Runs FOREIGN KEY (RunId) REFERENCES Runs(RunId) ON DELETE CASCADE
    );
    CREATE INDEX IX_BilledRecords_Run_Invoice
        ON BilledRecords(RunId, InvoiceId)
        INCLUDE (CustomerId, Amount, InvoiceDate, Status);
END;

IF OBJECT_ID(N'PaidRecords', N'U') IS NULL
BEGIN
    CREATE TABLE PaidRecords (
        RecordId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PaidRecords PRIMARY KEY,
        RunId INT NOT NULL,
        LineNumber INT NOT NULL,
        InvoiceId NVARCHAR(100) COLLATE Latin1_General_BIN2 NOT NULL,
        CustomerId NVARCHAR(100) NOT NULL,
        Amount DECIMAL(18, 2) NOT NULL,
        InvoiceDate DATE NOT NULL,
        Status NVARCHAR(20) NOT NULL,
        CONSTRAINT FK_PaidRecords_Runs FOREIGN KEY (RunId) REFERENCES Runs(RunId) ON DELETE CASCADE
    );
    CREATE INDEX IX_PaidRecords_Run_Invoice
        ON PaidRecords(RunId, InvoiceId)
        INCLUDE (CustomerId, Amount, InvoiceDate, Status);
END;

IF OBJECT_ID(N'RejectedRows', N'U') IS NULL
BEGIN
    CREATE TABLE RejectedRows (
        RejectedRowId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_RejectedRows PRIMARY KEY,
        RunId INT NOT NULL,
        FileSide NVARCHAR(10) NOT NULL,
        LineNumber INT NOT NULL,
        RawLine NVARCHAR(MAX) NOT NULL,
        Reason NVARCHAR(1000) NOT NULL,
        CONSTRAINT FK_RejectedRows_Runs FOREIGN KEY (RunId) REFERENCES Runs(RunId) ON DELETE CASCADE
    );
END;

IF OBJECT_ID(N'Mismatches', N'U') IS NULL
BEGIN
    CREATE TABLE Mismatches (
        MismatchId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Mismatches PRIMARY KEY,
        RunId INT NOT NULL,
        InvoiceId NVARCHAR(100) COLLATE Latin1_General_BIN2 NOT NULL,
        MismatchType NVARCHAR(40) NOT NULL,
        Reason NVARCHAR(1000) NOT NULL,
        BilledCustomerId NVARCHAR(100) NULL,
        PaidCustomerId NVARCHAR(100) NULL,
        BilledAmount DECIMAL(18, 2) NULL,
        PaidAmount DECIMAL(18, 2) NULL,
        BilledDate DATE NULL,
        PaidDate DATE NULL,
        BilledStatus NVARCHAR(20) NULL,
        PaidStatus NVARCHAR(20) NULL,
        DuplicateIn NVARCHAR(10) NULL,
        Reviewed BIT NOT NULL CONSTRAINT DF_Mismatches_Reviewed DEFAULT 0,
        ReviewNote NVARCHAR(1000) NULL,
        ReviewedAt DATETIME2 NULL,
        CONSTRAINT FK_Mismatches_Runs FOREIGN KEY (RunId) REFERENCES Runs(RunId) ON DELETE CASCADE
    );
    CREATE INDEX IX_Mismatches_Run_Type
        ON Mismatches(RunId, MismatchType, MismatchId);
END;
