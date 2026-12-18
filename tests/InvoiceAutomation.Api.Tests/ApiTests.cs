using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using InvoiceAutomation.Core;
using InvoiceAutomation.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace InvoiceAutomation.Api.Tests;

public sealed class ApiTests : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ApiFactory _factory;

    public ApiTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ListsRuns_FiltersMismatches_Reviews_Exports_AndReruns()
    {
        using var directory = new TempOutput();
        InvoiceGenerator.Generate(new GenerationRequest(25, 7, 9), directory.Path, "api");
        var pipeline = _factory.Services.GetRequiredService<RunPipeline>();
        var runs = _factory.Services.GetRequiredService<RunStore>();
        var runId = await runs.CreateAsync(
            "api",
            Path.Combine(directory.Path, "api_billed.csv"),
            Path.Combine(directory.Path, "api_paid.csv"),
            CancellationToken.None);
        var completed = await pipeline.ExecuteAsync(runId, CancellationToken.None);
        Assert.Equal(RunStatus.Completed, completed.Status);

        var client = _factory.CreateClient();
        var listed = await client.GetFromJsonAsync<List<RunRecord>>("/api/runs", JsonOptions);
        Assert.Contains(listed!, run => run.RunId == runId && run.MismatchCount == 7);

        var one = await client.GetFromJsonAsync<RunRecord>($"/api/runs/{runId}", JsonOptions);
        Assert.Equal(7, one!.MismatchCount);
        Assert.True(one.ElapsedMilliseconds >= 0);

        var filtered = await client.GetFromJsonAsync<PagedMismatches>(
            $"/api/runs/{runId}/mismatches?page=1&pageSize=10&type=DifferentAmount",
            JsonOptions);
        Assert.NotNull(filtered);
        Assert.All(filtered!.Items, item => Assert.Equal(MismatchType.DifferentAmount, item.MismatchType));
        Assert.True(filtered.Total >= 1);

        var unknown = await client.GetAsync($"/api/runs/{runId}/mismatches?type=Nope");
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        var first = filtered.Items[0];
        var review = await client.PostAsJsonAsync(
            $"/api/runs/{runId}/mismatches/{first.MismatchId}/review",
            new { note = "Checked the amount." });
        review.EnsureSuccessStatusCode();
        var reviewed = await review.Content.ReadFromJsonAsync<MismatchRecord>(JsonOptions);
        Assert.True(reviewed!.Reviewed);
        Assert.Equal("Checked the amount.", reviewed.ReviewNote);

        var missingNote = await client.PostAsJsonAsync(
            $"/api/runs/{runId}/mismatches/{first.MismatchId}/review",
            new { note = " " });
        Assert.Equal(HttpStatusCode.BadRequest, missingNote.StatusCode);

        var export = await client.GetAsync($"/api/runs/{runId}/mismatches/export?type=DifferentAmount");
        export.EnsureSuccessStatusCode();
        var csv = await export.Content.ReadAsStringAsync();
        Assert.StartsWith("InvoiceId,MismatchType", csv);
        Assert.Contains(first.InvoiceId, csv);
        Assert.Contains("Checked the amount.", csv);

        var rerun = await client.PostAsync($"/api/runs/{runId}/rerun", content: null);
        rerun.EnsureSuccessStatusCode();
        var after = await rerun.Content.ReadFromJsonAsync<RunRecord>(JsonOptions);
        Assert.Equal(RunStatus.Completed, after!.Status);
        Assert.Equal(7, after.MismatchCount);

        var missing = await client.GetAsync("/api/runs/99999999");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:InvoiceDb", SqlSettings.LocalDevConnectionString);
    }
}

internal sealed class TempOutput : IDisposable
{
    public TempOutput()
    {
        Path = Directory.CreateTempSubdirectory("invoice-api-").FullName;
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
