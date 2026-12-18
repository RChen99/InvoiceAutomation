namespace InvoiceAutomation.Worker;

public static class FileMover
{
    public static (string BilledPath, string PaidPath) MovePair(FilePair pair, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        var billed = MoveOne(pair.BilledPath, destinationDirectory);
        var paid = MoveOne(pair.PaidPath, destinationDirectory);
        return (billed, paid);
    }

    private static string MoveOne(string source, string destinationDirectory)
    {
        var name = Path.GetFileName(source);
        var destination = Path.Combine(destinationDirectory, name);
        if (File.Exists(destination))
        {
            var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
            var stem = Path.GetFileNameWithoutExtension(name);
            var extension = Path.GetExtension(name);
            destination = Path.Combine(destinationDirectory, $"{stem}-{stamp}{extension}");
        }

        File.Move(source, destination);
        return destination;
    }
}
