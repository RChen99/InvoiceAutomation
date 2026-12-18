namespace InvoiceAutomation.Worker;

/// <summary>
/// A file is ready when its size has stopped changing and it can be opened for reading.
/// That is how we wait out a copy that is still in progress.
/// </summary>
public static class FileStability
{
    public static async Task<bool> IsSettledAsync(string path, TimeSpan delay, CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length == 0)
        {
            return false;
        }

        var length = info.Length;
        var writtenAt = info.LastWriteTimeUtc;
        await Task.Delay(delay, cancellationToken);
        info.Refresh();
        if (!info.Exists || info.Length != length || info.LastWriteTimeUtc != writtenAt)
        {
            return false;
        }

        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return stream.Length == length;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
