using System.ComponentModel;
using System.Diagnostics;
using LithiumLauncher.Core.Launch;
using LithiumLauncher.Core.Platform;

namespace LithiumLauncher.Tests.Support;

public sealed class StubGame : IGameProcess
{
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Exit(int code) => _exit.TrySetResult(code);

    public Task<int> WaitForExitAsync(CancellationToken cancellationToken) => _exit.Task.WaitAsync(cancellationToken);

    public void Dispose()
    {
    }
}

public sealed class StubGames : IGameStarter
{
    public StubGame? Current { get; private set; }

    public ProcessStartInfo? Started { get; private set; }

    public Win32Exception? Refusal { get; set; }

    public IGameProcess Start(ProcessStartInfo start)
    {
        if (Refusal is not null)
        {
            throw Refusal;
        }

        Started = start;
        return Current = new StubGame();
    }
}

public sealed class StubRegistry : IRegistryReader
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public bool IsAvailable { get; set; } = true;

    public string? Read(string key, string name) => _values.GetValueOrDefault($"{key}|{name}");

    public StubRegistry Set(string key, string name, string value)
    {
        _values[$"{key}|{name}"] = value;
        return this;
    }
}

public sealed class StubShortcuts : IShortcutWriter
{
    public string? Path { get; private set; }

    public string? Target { get; private set; }

    public Exception? Refusal { get; set; }

    public void Write(string shortcutPath, string targetPath, string description)
    {
        if (Refusal is not null)
        {
            throw Refusal;
        }

        (Path, Target) = (shortcutPath, targetPath);
    }
}
