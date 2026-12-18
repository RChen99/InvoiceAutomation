using System.Text.Json.Serialization;
using InvoiceAutomation.Core;
using InvoiceAutomation.Data;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddOpenApi();
var connectionString = SqlSettings.GetConnectionString(builder.Configuration);
builder.Services.AddSingleton(new InvoiceDatabase(connectionString));
builder.Services.AddSingleton<RunStore>();
builder.Services.AddSingleton<InvoiceLoader>();
builder.Services.AddSingleton<InvoiceComparer>();
builder.Services.AddSingleton<RunPipeline>();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod());
});

var app = builder.Build();
app.UseCors();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

await app.Services.GetRequiredService<InvoiceDatabase>().EnsureCreatedAsync(CancellationToken.None);

app.MapGet("/api/runs", async (RunStore runs, CancellationToken cancellationToken) =>
    Results.Ok(await runs.ListAsync(cancellationToken)));

app.MapGet("/api/runs/{runId:int}", async (int runId, RunStore runs, CancellationToken cancellationToken) =>
{
    var run = await runs.GetAsync(runId, cancellationToken);
    return run is null ? Results.NotFound() : Results.Ok(run);
});

app.MapGet("/api/runs/{runId:int}/mismatches", async (
    int runId,
    int? page,
    int? pageSize,
    string? type,
    RunStore runs,
    CancellationToken cancellationToken) =>
{
    if (await runs.GetAsync(runId, cancellationToken) is null)
    {
        return Results.NotFound();
    }

    if (!TryParseType(type, out var mismatchType, out var error))
    {
        return Results.BadRequest(new { error });
    }

    var mismatches = await runs.ListMismatchesAsync(runId, page ?? 1, pageSize ?? 50, mismatchType, cancellationToken);
    return Results.Ok(mismatches);
});

app.MapPost("/api/runs/{runId:int}/rerun", async (int runId, RunPipeline pipeline, RunStore runs, CancellationToken cancellationToken) =>
{
    if (await runs.GetAsync(runId, cancellationToken) is null)
    {
        return Results.NotFound();
    }

    var run = await pipeline.ExecuteAsync(runId, cancellationToken);
    return Results.Ok(run);
});

app.MapPost("/api/runs/{runId:int}/mismatches/{mismatchId:int}/review", async (
    int runId,
    int mismatchId,
    ReviewNote body,
    RunStore runs,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(body.Note))
    {
        return Results.BadRequest(new { error = "A review note is required." });
    }

    var mismatch = await runs.ReviewAsync(runId, mismatchId, body.Note, cancellationToken);
    return mismatch is null ? Results.NotFound() : Results.Ok(mismatch);
});

app.MapGet("/api/runs/{runId:int}/mismatches/export", async (
    int runId,
    string? type,
    RunStore runs,
    CancellationToken cancellationToken) =>
{
    var run = await runs.GetAsync(runId, cancellationToken);
    if (run is null)
    {
        return Results.NotFound();
    }

    if (!TryParseType(type, out var mismatchType, out var error))
    {
        return Results.BadRequest(new { error });
    }

    var stream = new MemoryStream();
    await runs.WriteMismatchesCsvAsync(runId, mismatchType, stream, cancellationToken);
    stream.Position = 0;
    return Results.File(stream, "text/csv; charset=utf-8", $"{run.Name}-mismatches.csv");
});

app.Run();

static bool TryParseType(string? type, out MismatchType? mismatchType, out string error)
{
    mismatchType = null;
    error = "";
    if (string.IsNullOrWhiteSpace(type))
    {
        return true;
    }

    if (Enum.TryParse<MismatchType>(type, ignoreCase: false, out var parsed))
    {
        mismatchType = parsed;
        return true;
    }

    error = "Unknown mismatch type. Use one of: " + string.Join(", ", Enum.GetNames<MismatchType>()) + ".";
    return false;
}

public sealed record ReviewNote(string? Note);

public partial class Program;
