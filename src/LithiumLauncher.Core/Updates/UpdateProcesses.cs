using System.ComponentModel;
using System.Diagnostics;

namespace LithiumLauncher.Core.Updates;

public interface IUpdateProcess : IDisposable
{
    int? ExitCode { get; }

    void Kill();
}

public interface IUpdateProcesses
{
    IUpdateProcess Start(string path, IReadOnlyList<string> arguments);

    Task<bool> WaitForExitAsync(int processId, TimeSpan timeout);
}

public sealed class SystemUpdateProcesses : IUpdateProcesses
{
    public IUpdateProcess Start(string path, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return new StartedProcess(Process.Start(start) ?? throw new Win32Exception());
    }

    public async Task<bool> WaitForExitAsync(int processId, TimeSpan timeout)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return true;
        }

        using (process)
        {
            using var deadline = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                return true;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
            catch (Exception exception) when (exception is OperationCanceledException or Win32Exception)
            {
                return false;
            }
        }
    }

    private sealed class StartedProcess(Process process) : IUpdateProcess
    {
        public int? ExitCode => process.HasExited ? process.ExitCode : null;

        public void Kill()
        {
            try
            {
                process.Kill();
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
            {
            }
        }

        public void Dispose() => process.Dispose();
    }
}

public sealed class UpdateSignal : IDisposable
{
    private readonly Mutex _mutex;

    private UpdateSignal(Mutex mutex) => _mutex = mutex;

    public static UpdateSignal Raise(int launcherProcessId) => new(new Mutex(initiallyOwned: false, GetName(launcherProcessId)));

    public static bool IsRaised(int launcherProcessId)
    {
        if (!Mutex.TryOpenExisting(GetName(launcherProcessId), out var mutex))
        {
            return false;
        }

        mutex.Dispose();
        return true;
    }

    public void Dispose() => _mutex.Dispose();

    private static string GetName(int launcherProcessId) => $@"Local\LithiumRR-Launcher-Update-{launcherProcessId}";
}
