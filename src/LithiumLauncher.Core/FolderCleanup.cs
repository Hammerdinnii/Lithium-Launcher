namespace LithiumLauncher.Core;

public static class FolderCleanup
{
    private const int Attempts = 8;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    public static async Task<Exception?> TryDeleteAsync(string folder)
    {
        for (var attempt = 1; Directory.Exists(folder); attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt == Attempts)
                {
                    return exception;
                }
            }

            await Task.Delay(Pause).ConfigureAwait(false);
        }

        return null;
    }
}
