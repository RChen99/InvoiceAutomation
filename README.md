# InvoiceAutomation

Compares two large invoice CSV files, **billed** and **paid**, and flags every record that does not match. It runs on one PC. A run of 1 million rows in each file, with 500 planted mistakes, is the check that it is finished.

Login, cloud hosting, and AI features are not part of this project.

## What to install

On the Windows PC that will run the comparison:

1. [.NET 10 SDK](https://dotnet.microsoft.com/download)
2. [SQL Server Developer edition](https://www.microsoft.com/sql-server/sql-server-downloads)
3. [Node.js 22](https://nodejs.org/)

SQL Server Developer edition does not install on macOS. On a Mac, install .NET 10 and Node.js 22, then start the included SQL container:

```bash
docker compose up -d
```

The container listens on `127.0.0.1:1433`. The sample `sa` password is `Inv0ice_Dev_Pass1`. Change that password in `docker-compose.yml` and in both `appsettings.json` files if this machine is shared.

## Connection string

`src/InvoiceAutomation.Worker/appsettings.json` and `src/InvoiceAutomation.Api/appsettings.json` both contain:

```text
Server=127.0.0.1,1433;Database=InvoiceAutomation;User Id=sa;Password=Inv0ice_Dev_Pass1;TrustServerCertificate=True;Encrypt=True
```

The worker and the API create the `InvoiceAutomation` database and its tables the first time they start. You do not need to run a SQL script by hand.

For SQL Server on Windows with Windows authentication, replace that value with:

```text
Server=localhost;Database=InvoiceAutomation;Trusted_Connection=True;TrustServerCertificate=True
```

## Run it

From the project folder:

```bash
dotnet test
dotnet run --project src/InvoiceAutomation.Generator -- --rows 1000 --errors 25 --seed 42 --name sample --output data/Incoming
dotnet run --project src/InvoiceAutomation.Worker
dotnet run --project src/InvoiceAutomation.Api
```

In a fourth terminal:

```bash
cd web
npm install
npm run dev
```

Open http://localhost:5173. The API is http://localhost:5080.

The worker watches `data/Incoming` for a pair named `name_billed.csv` and `name_paid.csv`. It waits until both files have stopped growing, loads them into SQL Server in batches of 5,000 rows, and moves the pair to `data/Processed`. A failed run is logged and the files move to `data/Failed`.

## Test files

```bash
dotnet run --project src/InvoiceAutomation.Generator -- --rows 1000000 --errors 500 --seed 42 --output ./out
```

`--rows` is the number of invoice records. `--errors` cannot be higher than `--rows`, because each record gets at most one planted mistake. `--seed` makes the same numbers produce the same files again. `--name sample` writes `sample_billed.csv` and `sample_paid.csv` instead of `billed.csv` and `paid.csv`.

Invoice columns: `InvoiceId`, `CustomerId`, `Amount`, `InvoiceDate`, `Status` (`Open`, `Paid`, `Cancelled`).

`answer_key.csv` lists every planted mistake. The comparison is correct when it finds those rows and no others.

## Measured time

Measured on this Apple Silicon Mac with the local SQL container, seed 42:

| Step | Time |
| --- | --- |
| Generate 1,000,000 rows and 500 planted errors | 1.7 seconds |
| Load both files and compare them | 12.2 seconds |
| Total | 14.0 seconds |

The run found all 500 planted errors and no others. The same check is `OneMillionRows_FindsThePlantedErrorsAndNothingElse` in the test project.

## Projects

- `InvoiceAutomation.Core` holds the invoice shape, the CSV reader, and the test-data generator.
- `InvoiceAutomation.Generator` is the console app.
- `InvoiceAutomation.Data` loads files and compares them in SQL Server.
- `InvoiceAutomation.Worker` watches the Incoming folder.
- `InvoiceAutomation.Api` is the REST API.
- `web` is the one React page.
- `tests` contains the xUnit projects.
