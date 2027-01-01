using System.ComponentModel;
using LithiumLauncher.Core.Updates;
using LithiumLauncher.Tests.Support;

namespace LithiumLauncher.Tests;

public sealed class LauncherSwapTests : IDisposable
{
    private static readonly byte[] OldProgram = TestPrograms.Create("launcher 1.2.0");
    private static readonly byte[] NewProgram = TestPrograms.Create("launcher 1.3.0");

    private readonly TestWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly StubUpdateProcesses _processes = new();
    private readonly int _launcherId = Random.Shared.Next(1_000_000, int.MaxValue);
    private readonly Instance _instance = new();

    public LauncherSwapTests()
    {
        TestPrograms.Write(Target, "launcher 1.2.0");
        TestPrograms.Write(Staged, "launcher 1.3.0");
        _processes.OnStart = (path, _) =>
        {
            Assert.False(_instance.IsClaimed);
            if (path == Target)
            {
                File.Delete($"{Target}.old");
            }
        };
    }

    private string Folder => Path.Combine(_workspace.Root, "my launcher");

    private string Target => Path.Combine(Folder, "LithiumRR-Launcher (1).exe");

    private string Staged => Path.Combine(_workspace.Paths.Updates, "LithiumRR-Launcher-1.3.0.exe");

    [Fact]
    public async Task NewVersionReplacesTheLauncher()
    {
        var hadBackup = false;
        _processes.OnStart = (_, _) =>
        {
            hadBackup = File.ReadAllBytes($"{Target}.old").SequenceEqual(OldProgram);
            File.Delete($"{Target}.old");
        };

        Assert.Equal(SwapResult.Updated, await SwapAsync());

        Assert.True(hadBackup);
        AssertInstalled(NewProgram);
        var (path, arguments) = Assert.Single(_processes.Started);
        Assert.Equal(Target, path);
        Assert.Equal(["--cleanup-update", Staged], arguments);
    }

    [Fact]
    public async Task SwapAndCleanupLeaveOnlyTheNewVersion()
    {
        Task? cleanup = null;
        _processes.OnStart = (path, _) => cleanup = Task.Run(
            () => new UpdateCleanup(_workspace.Paths, _log, pause: TimeSpan.FromMilliseconds(20)).RunAsync(path, Staged));

        Assert.Equal(SwapResult.Updated, await SwapAsync());
        await cleanup!;

        AssertInstalled(NewProgram);
        Assert.Empty(Directory.GetFiles(_workspace.Paths.Updates));
    }

    [Fact]
    public async Task OldBackupIsReplaced()
    {
        TestPrograms.Write($"{Target}.old", "launcher 1.1.0");
        TestPrograms.Write($"{Target}.new", "left by a crash");

        Assert.Equal(SwapResult.Updated, await SwapAsync());

        AssertInstalled(NewProgram);
    }

    [Theory]
    [InlineData(Step.Copy)]
    [InlineData(Step.DamagedCopy)]
    [InlineData(Step.MoveAway)]
    [InlineData(Step.MoveIn)]
    [InlineData(Step.DamagedMove)]
    public async Task FailedReplacementPutsTheOldVersionBack(Step step)
    {
        Assert.Equal(SwapResult.NotReplaced, await SwapAsync(new FailingFiles(step)));

        AssertInstalled(OldProgram);
        var (path, arguments) = Assert.Single(_processes.Started);
        Assert.Equal(Target, path);
        Assert.Equal(["--update-failed", "NotReplaced", "--cleanup-update", Staged], arguments);
    }

    [Fact]
    public async Task ShortLockIsWaitedOut()
    {
        Assert.Equal(SwapResult.Updated, await SwapAsync(new FailingFiles(Step.MoveAway, times: 2)));

        AssertInstalled(NewProgram);
    }

    [Fact]
    public async Task BackupIsStartedWhenItCannotBePutBack()
    {
        Assert.Equal(SwapResult.NotReplaced, await SwapAsync(new FailingFiles(Step.MoveInAndBack)));

        Assert.Equal(OldProgram, await File.ReadAllBytesAsync($"{Target}.old"));
        Assert.Equal($"{Target}.old", Assert.Single(_processes.Started).Path);
    }

    [Fact]
    public async Task NewVersionThatCrashesIsRolledBack()
    {
        _processes.OnStart = (_, process) => process.ExitCode = _processes.Started.Count == 1 ? 7 : 0;

        Assert.Equal(SwapResult.DidNotStart, await SwapAsync());

        AssertInstalled(OldProgram);
        Assert.Equal([Target, Target], _processes.Started.Select(start => start.Path));
        Assert.Equal(["--update-failed", "DidNotStart", "--cleanup-update", Staged], _processes.Started[1].Arguments);
    }

    [Fact]
    public async Task NewVersionThatIsBlockedIsRolledBack()
    {
        _processes.OnStart = (_, _) =>
        {
            if (_processes.Started.Count == 1)
            {
                throw new Win32Exception(225);
            }
        };

        Assert.Equal(SwapResult.DidNotStart, await SwapAsync());

        AssertInstalled(OldProgram);
        Assert.Equal(2, _processes.Started.Count);
    }

    [Fact]
    public async Task NewVersionThatKeepsRunningIsKept()
    {
        _processes.OnStart = null;

        Assert.Equal(SwapResult.Updated, await SwapAsync());

        Assert.Equal(NewProgram, await File.ReadAllBytesAsync(Target));
        Assert.Single(_processes.Started);
    }

    [Fact]
    public async Task NewVersionThatFindsAnOpenLauncherIsKept()
    {
        _processes.OnStart = (_, process) => process.ExitCode = 0;

        Assert.Equal(SwapResult.Updated, await SwapAsync());

        Assert.Equal(NewProgram, await File.ReadAllBytesAsync(Target));
    }

    [Fact]
    public async Task LauncherThatDoesNotCloseIsLeftAlone()
    {
        _processes.LauncherCloses = false;

        Assert.Equal(SwapResult.StillRunning, await SwapAsync());

        AssertInstalled(OldProgram);
        Assert.Equal("StillRunning", Assert.Single(_processes.Started).Arguments[1]);
    }

    [Fact]
    public async Task AnotherOpenLauncherIsLeftAlone()
    {
        _instance.IsClaimed = true;

        Assert.Equal(SwapResult.AlreadyOpen, await SwapAsync());

        AssertInstalled(OldProgram);
        Assert.Empty(_processes.Started);
    }

    [Fact]
    public async Task LauncherKnowsThatTheSwapHasStarted()
    {
        var raised = false;
        Assert.False(UpdateSignal.IsRaised(_launcherId));
        _processes.OnStart = (_, _) => raised = UpdateSignal.IsRaised(_launcherId);

        await SwapAsync();

        Assert.True(raised);
        Assert.False(UpdateSignal.IsRaised(_launcherId));
    }

    [Theory]
    [InlineData("missing.exe")]
    [InlineData("notes.txt")]
    [InlineData("text.exe")]
    [InlineData("dotnet.exe")]
    public async Task OnlyARealProgramIsReplaced(string name)
    {
        var path = Path.Combine(Folder, name);
        if (name == "text.exe")
        {
            await File.WriteAllTextAsync(path, "not a program");
        }
        else if (name != "missing.exe")
        {
            TestPrograms.Write(path, "something else");
        }

        await AssertRefusedAsync(Staged, Arguments with { Target = path });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("LithiumRR-Launcher.exe")]
    public Task TargetMustBeAWholePath(string? target) => AssertRefusedAsync(Staged, Arguments with { Target = target });

    [Fact]
    public Task TargetInsideTheUpdateFolderIsRefused() => AssertRefusedAsync(Staged, Arguments with { Target = Staged });

    [Fact]
    public async Task OnlyAStagedFileMayReplaceTheLauncher()
    {
        var elsewhere = TestPrograms.Write(Path.Combine(_workspace.Root, "downloads", "LithiumRR-Launcher-1.3.0.exe"), "launcher 1.3.0");

        await AssertRefusedAsync(elsewhere, Arguments);
        await AssertRefusedAsync(null, Arguments);
    }

    [Fact]
    public async Task ProcessIdIsNeeded()
    {
        await AssertRefusedAsync(Staged, Arguments with { ProcessId = null });
        await AssertRefusedAsync(Staged, Arguments with { ProcessId = Environment.ProcessId });
    }

    public void Dispose() => _workspace.Dispose();

    private UpdateArguments Arguments => new() { IsSwap = true, ProcessId = _launcherId, Target = Target };

    private LauncherSwap CreateSwap(ISwapFiles? files = null) => new(_workspace.Paths, _log, _processes, _instance.Claim, files, new SwapOptions
    {
        StartTimeout = TimeSpan.FromMilliseconds(200),
        Pause = TimeSpan.FromMilliseconds(5),
        Attempts = 4
    });

    private Task<SwapResult> SwapAsync(ISwapFiles? files = null) => CreateSwap(files).RunAsync(Staged, Arguments);

    private async Task AssertRefusedAsync(string? staged, UpdateArguments arguments)
    {
        Assert.Equal(SwapResult.Refused, await CreateSwap().RunAsync(staged, arguments));
        Assert.Equal(OldProgram, await File.ReadAllBytesAsync(Target));
        Assert.Empty(_processes.Started);
    }

    private void AssertInstalled(byte[] program)
    {
        Assert.Equal([Target], Directory.GetFiles(Folder));
        Assert.Equal(program, File.ReadAllBytes(Target));
    }

    public enum Step
    {
        Copy,
        DamagedCopy,
        MoveAway,
        MoveIn,
        DamagedMove,
        MoveInAndBack
    }

    private sealed class FailingFiles(Step step, int times = int.MaxValue) : ISwapFiles
    {
        private readonly SystemSwapFiles _system = new();
        private int _left = times;

        public void Copy(string source, string destination)
        {
            FailAt(Step.Copy);
            _system.Copy(source, destination);
            if (step == Step.DamagedCopy)
            {
                Damage(destination);
            }
        }

        public void Move(string source, string destination)
        {
            if (destination.EndsWith(".old", StringComparison.Ordinal))
            {
                FailAt(Step.MoveAway);
            }
            else if (source.EndsWith(".new", StringComparison.Ordinal))
            {
                FailAt(Step.MoveIn, Step.MoveInAndBack);
            }
            else
            {
                FailAt(Step.MoveInAndBack);
            }

            _system.Move(source, destination);
            if (step == Step.DamagedMove && source.EndsWith(".new", StringComparison.Ordinal))
            {
                Damage(destination);
            }
        }

        private static void Damage(string path)
        {
            using var stream = new FileStream(path, FileMode.Append);
            stream.WriteByte(0);
        }

        private void FailAt(params Step[] steps)
        {
            if (steps.Contains(step) && _left-- > 0)
            {
                throw new IOException("locked");
            }
        }
    }

    private sealed class Instance : IDisposable
    {
        public bool IsClaimed { get; set; }

        public IDisposable? Claim()
        {
            if (IsClaimed)
            {
                return null;
            }

            IsClaimed = true;
            return this;
        }

        public void Dispose() => IsClaimed = false;
    }
}
