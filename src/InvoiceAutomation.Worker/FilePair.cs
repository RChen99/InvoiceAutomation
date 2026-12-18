namespace InvoiceAutomation.Worker;

public sealed record FilePair(string Name, string BilledPath, string PaidPath);

public sealed record WatchSettings(
    string Incoming,
    string Processed,
    string Failed,
    TimeSpan PollInterval,
    TimeSpan SettleDelay);

public static class FilePairs
{
    public static IReadOnlyList<FilePair> Find(string incomingDirectory)
    {
        if (!Directory.Exists(incomingDirectory))
        {
            return [];
        }

        var pairs = new List<FilePair>();
        foreach (var billedPath in Directory.EnumerateFiles(incomingDirectory, "*_billed.csv"))
        {
            var fileName = Path.GetFileName(billedPath);
            const string suffix = "_billed.csv";
            if (!fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = fileName[..^suffix.Length];
            if (name.Length == 0)
            {
                continue;
            }

            var paidPath = Path.Combine(incomingDirectory, name + "_paid.csv");
            if (!File.Exists(paidPath))
            {
                paidPath = Directory.EnumerateFiles(incomingDirectory, "*_paid.csv")
                    .FirstOrDefault(path => string.Equals(Path.GetFileName(path), name + "_paid.csv", StringComparison.OrdinalIgnoreCase))
                    ?? paidPath;
            }

            if (File.Exists(paidPath))
            {
                pairs.Add(new FilePair(name, billedPath, paidPath));
            }
        }

        return pairs.OrderBy(pair => pair.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
