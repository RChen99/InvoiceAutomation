using InvoiceAutomation.Data;
using InvoiceAutomation.Worker;

var builder = Host.CreateApplicationBuilder(args);
var connectionString = SqlSettings.GetConnectionString(builder.Configuration);
var contentRoot = builder.Environment.ContentRootPath;

builder.Services.AddSingleton(new InvoiceDatabase(connectionString));
builder.Services.AddSingleton<RunStore>();
builder.Services.AddSingleton<InvoiceLoader>();
builder.Services.AddSingleton<InvoiceComparer>();
builder.Services.AddSingleton<RunPipeline>();
builder.Services.AddSingleton(ReadWatchSettings(builder.Configuration, contentRoot));
builder.Services.AddHostedService<FolderWatchService>();

var host = builder.Build();
host.Run();

static WatchSettings ReadWatchSettings(IConfiguration configuration, string contentRoot)
{
    string Folder(string key, string fallback)
    {
        var configured = configuration[$"Folders:{key}"];
        var relative = string.IsNullOrWhiteSpace(configured) ? fallback : configured;
        return Path.GetFullPath(Path.Combine(contentRoot, relative));
    }

    var pollMs = int.TryParse(configuration["Watch:PollIntervalMs"], out var poll) ? poll : 1000;
    var settleMs = int.TryParse(configuration["Watch:SettleDelayMs"], out var settle) ? settle : 400;
    return new WatchSettings(
        Folder("Incoming", "../../data/Incoming"),
        Folder("Processed", "../../data/Processed"),
        Folder("Failed", "../../data/Failed"),
        TimeSpan.FromMilliseconds(Math.Max(100, pollMs)),
        TimeSpan.FromMilliseconds(Math.Max(0, settleMs)));
}
