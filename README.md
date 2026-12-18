# InvoiceAutomation

Compares two large invoice CSV files, **billed** and **paid**, and flags every record that does not match. It runs on one Windows PC and is built to handle 1 million rows in each file.

The pieces are:

- A C# console app that creates test files
- A C# background worker that loads the files into SQL Server and compares them
- An ASP.NET Core API
- One React page
- xUnit tests

Login, cloud hosting, and AI features are not part of this project.

## What you need

On the Windows PC that will run the comparison:

1. [.NET 10 SDK](https://dotnet.microsoft.com/download)
2. [SQL Server Developer edition](https://www.microsoft.com/sql-server/sql-server-downloads)
3. [Node.js 22](https://nodejs.org/) (for the web page)

This repository was also built on a Mac. .NET 10 is installed for the current user in `~/.dotnet`. SQL Server Developer edition does not install on macOS, so the database steps use a SQL Server container. That container setup is added with the load and compare stages.

## Test data generator

The generator writes three files:

- `billed.csv`
- `paid.csv`
- `answer_key.csv` (every planted mistake, one per record)

```bash
dotnet test
dotnet run --project src/InvoiceAutomation.Generator -- --rows 1000 --errors 10 --seed 42 --output ./out
```

`--rows` is the number of invoice records. `--errors` is how many mismatches to plant, and it cannot be higher than `--rows`. `--seed` makes the same numbers produce the same files again.

Columns in the invoice files: `InvoiceId`, `CustomerId`, `Amount`, `InvoiceDate`, `Status` (`Open`, `Paid`, `Cancelled`).

Planted mismatch types: missing from billed, missing from paid, duplicate id, different customer, different amount, different date, different status.
