// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.Data.Settings;
using Ft8Client.Tests.Shared;
using CommandResult = Ft8Client.App.Services.OldDebInstall.CommandResult;

namespace Ft8Client.App.Tests;

/// <summary>
/// The Linux .deb left beside an AppImage or tarball: finding it with dpkg-query, telling it apart from the running copy,
/// removing it through pkexec (stood in for: the password prompt needs a person), and the update bar that offers it.
/// </summary>
public sealed class OldDebInstallTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("costas-olddeb-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>A stand-in for dpkg-query and pkexec: answers from a script of results and records each call.</summary>
    private sealed class FakeSystem
    {
        public bool Installed { get; set; } = true;
        public string Version { get; set; } = "0.1.1142";
        public CommandResult? Pkexec { get; set; } = new(0, string.Empty);
        public bool PkexecRemoves { get; set; } = true;
        public bool DpkgMissing { get; set; }
        public List<string> Calls { get; } = [];

        public Task<CommandResult?> Run(string file, IReadOnlyList<string> args, TimeSpan timeout)
        {
            Calls.Add(file + " " + string.Join(' ', args));
            if (file == "dpkg-query")
            {
                if (DpkgMissing) return Task.FromResult<CommandResult?>(null);
                return Task.FromResult<CommandResult?>(Installed
                    ? new CommandResult(0, $"installed\t{Version}")
                    : new CommandResult(1, string.Empty));
            }
            if (file == "pkexec")
            {
                if (PkexecRemoves && Pkexec is { ExitCode: 0 }) Installed = false;
                return Task.FromResult(Pkexec);
            }
            throw new InvalidOperationException("Unexpected program " + file);
        }
    }

    [Theory]
    [InlineData("installed\t0.1.1142", "0.1.1142")]
    [InlineData("installed\t0.1.1142\n", "0.1.1142")]
    [InlineData("installed\t", "")]
    [InlineData("installed", "")]
    public void Parse_Installed_GivesTheVersion(string output, string version)
    {
        OldDebInstall.Parse(output).Should().Be(version);
    }

    [Theory]
    [InlineData("config-files\t0.1.1142")]
    [InlineData("half-installed\t0.1.1142")]
    [InlineData("not-installed\t")]
    [InlineData("")]
    [InlineData("Installed\t0.1.1142")]
    public void Parse_NotInstalled_None(string output)
    {
        OldDebInstall.Parse(output).Should().BeNull("a package with no program on disk has nothing to open or remove");
    }

    [Theory]
    [InlineData("/tmp/.mount_CostasXyZ12/", true)]
    [InlineData("/home/ron/Costas-0.1.1100-linux-x64/", true)]
    [InlineData("/opt/costas2/", true)]
    [InlineData("/opt/costas/", false)]
    [InlineData("/opt/costas", false)]
    [InlineData("/opt/costas/bin/", false)]
    public void IsSeparateFrom_RunningCopy_OnlyAnotherFolderCounts(string appDir, bool separate)
    {
        OldDebInstall.IsSeparateFrom(appDir).Should().Be(separate);
    }

    [Fact]
    public async Task FindAsync_PackageInstalled_AsksDpkgAndGivesVersion()
    {
        var sys = new FakeSystem();

        var old = await OldDebInstall.FindAsync(sys.Run);

        old!.Version.Should().Be("0.1.1142");
        sys.Calls.Should().Equal("dpkg-query -W -f=${db:Status-Status}\t${Version} costas");
    }

    [Fact]
    public async Task FindAsync_NotInstalled_None()
    {
        (await OldDebInstall.FindAsync(new FakeSystem { Installed = false }.Run)).Should().BeNull();
    }

    [Fact]
    public async Task FindAsync_NoDpkg_None()
    {
        (await OldDebInstall.FindAsync(new FakeSystem { DpkgMissing = true }.Run)).Should().BeNull("Fedora and other non-Debian systems have no dpkg");
    }

    [Fact]
    public async Task Notice_InstalledVersion_SaysWhereAndWhy()
    {
        var old = await OldDebInstall.FindAsync(new FakeSystem().Run);

        old!.Notice.Should().Be("An old copy of Costas (0.1.1142) from the .deb package is still installed in /opt/costas. It does not update itself, and the costas command still opens it.");
        old.RemoveTip.Should().Contain("password").And.Contain("log and settings are kept");
        old.Removing.Should().Contain("password");
    }

    [Fact]
    public async Task Notice_NoVersion_LeavesItOut()
    {
        var old = await OldDebInstall.FindAsync(new FakeSystem { Version = string.Empty }.Run);

        old!.Notice.Should().StartWith("An old copy of Costas from the .deb package is still installed in /opt/costas. ");
    }

    [Fact]
    public async Task RemoveAsync_PasswordGiven_RemovesThePackage()
    {
        var sys = new FakeSystem();
        var old = await OldDebInstall.FindAsync(sys.Run);

        (await old!.RemoveAsync()).Should().BeNull();

        sys.Calls.Should().Contain("pkexec dpkg -r costas");
        sys.Calls[^1].Should().StartWith("dpkg-query", "it checks the package is really gone");
    }

    [Fact]
    public async Task RemoveAsync_PromptCancelled_SaysSo()
    {
        var sys = new FakeSystem { Pkexec = new CommandResult(126, string.Empty) };
        var old = await OldDebInstall.FindAsync(sys.Run);

        (await old!.RemoveAsync()).Should().Be("Not removed: the password prompt was cancelled.");
    }

    [Fact]
    public async Task RemoveAsync_NoPkexec_GivesTheTerminalCommand()
    {
        var sys = new FakeSystem { Pkexec = null };
        var old = await OldDebInstall.FindAsync(sys.Run);

        (await old!.RemoveAsync()).Should().Be("Could not ask for the password here. Remove it in a terminal: sudo apt remove costas");
    }

    [Theory]
    [InlineData(127)]
    [InlineData(1)]
    public async Task RemoveAsync_PkexecFails_GivesTheTerminalCommand(int exit)
    {
        var sys = new FakeSystem { Pkexec = new CommandResult(exit, string.Empty) };
        var old = await OldDebInstall.FindAsync(sys.Run);

        (await old!.RemoveAsync()).Should().Be("The old copy is still installed. Remove it in a terminal: sudo apt remove costas");
    }

    [Fact]
    public async Task RemoveAsync_ExitZeroButStillInstalled_GivesTheTerminalCommand()
    {
        var sys = new FakeSystem { PkexecRemoves = false };
        var old = await OldDebInstall.FindAsync(sys.Run);

        (await old!.RemoveAsync()).Should().Contain("sudo apt remove costas", "dpkg said nothing went wrong but the package is still there");
    }

    [Fact]
    public async Task RemoveAsync_RemovedAnotherWay_CountsAsDone()
    {
        // pkexec failed (say, no polkit agent) but the operator ran apt remove in a terminal meanwhile.
        var sys = new FakeSystem { Pkexec = new CommandResult(127, string.Empty) };
        var old = await OldDebInstall.FindAsync(sys.Run);
        sys.Installed = false;

        (await old!.RemoveAsync()).Should().BeNull();
    }

    [Fact]
    public async Task DefaultRun_RealProgram_GivesExitCodeAndOutput()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The .deb is Linux only.");
        var script = Path.Combine(_dir, "dpkg-query");
        ExecutableScript.Write(script, "#!/bin/sh\nprintf 'installed\\t%s' \"$3\"\nexit 0\n");

        var result = await OldDebInstall.DefaultRun(script, ["-W", "-f=x", "0.1.9"], TimeSpan.FromSeconds(30));

        result.Should().Be(new CommandResult(0, "installed\t0.1.9"));
    }

    [Fact]
    public async Task DefaultRun_FailingProgram_GivesItsExitCode()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The .deb is Linux only.");
        var script = Path.Combine(_dir, "pkexec");
        ExecutableScript.Write(script, "#!/bin/sh\necho 'Not authorized' >&2\nexit 126\n");

        (await OldDebInstall.DefaultRun(script, [], TimeSpan.FromSeconds(30)))!.ExitCode.Should().Be(126);
    }

    [Fact]
    public async Task DefaultRun_MissingProgram_None()
    {
        (await OldDebInstall.DefaultRun(Path.Combine(_dir, "no-such-program"), [], TimeSpan.FromSeconds(30))).Should().BeNull();
    }

    [Fact]
    public async Task DefaultRun_Hangs_KilledAtTheTimeLimit()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The .deb is Linux only.");
        var script = Path.Combine(_dir, "hang");
        var pidFile = Path.Combine(_dir, "hang.pid");
        ExecutableScript.Write(script, $"#!/bin/sh\necho $$ > '{pidFile}'\nexec sleep 600\n");

        var result = await OldDebInstall.DefaultRun(script, [], TimeSpan.FromSeconds(1));

        result.Should().BeNull();
        var pid = int.Parse(File.ReadAllText(pidFile).Trim(), System.Globalization.CultureInfo.InvariantCulture);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (Alive(pid) && DateTime.UtcNow < deadline) await Task.Delay(50, TestContext.Current.CancellationToken);
        Alive(pid).Should().BeFalse("the hung program is killed, not left running");
    }

    private static bool Alive(int pid)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    [Fact]
    public async Task FindAsync_NotLinuxWithNoRunner_None()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "On Linux it asks the real dpkg.");
        (await OldDebInstall.FindAsync()).Should().BeNull();
    }

    [Theory]
    [InlineData("/tmp/.mount_CostasAb12/usr/bin/Costas", true)]
    [InlineData("/home/ron/Costas-0.1.1100-linux-x64/Costas", true)]
    [InlineData("/usr/share/dotnet/dotnet", false)]
    [InlineData("/home/ron/costas/tests/bin/testhost", false)]
    [InlineData("/home/ron/costas/tests/bin/Ft8Client.App.Tests", false)]
    [InlineData(null, false)]
    public void IsCostasProgram_ProcessPath_OnlyThePublishedApp(string? path, bool costas)
    {
        UpdateService.IsCostasProgram(path).Should().Be(costas, "tests and dotnet runs on a developer's PC must not offer to remove their .deb");
    }

    private (UpdateService Updates, UpdateBarViewModel Bar) Bar()
    {
        var s = new AppSettings();
        s.Updates.CheckEnabled = false;
        var settings = new AppSettingsAccessor(new SettingsStore(Path.Combine(_dir, "settings.json")), s);
        var updates = new UpdateService(settings, Path.Combine(_dir, "downloads"), Path.Combine(_dir, "logs"));
        var bar = new UpdateBarViewModel(updates, () => false, () => { });
        return (updates, bar);
    }

    [Fact]
    public async Task FindOldDebAsync_Installed_BarOffersRemoval()
    {
        var (updates, bar) = Bar();
        using var _ = updates;
        var sys = new FakeSystem();

        await updates.FindOldDebAsync(_ => OldDebInstall.FindAsync(sys.Run));

        updates.OldCopy.Should().BeOfType<OldDebInstall>();
        bar.OldCopyVisible.Should().BeTrue();
        bar.OldCopyText.Should().Contain("0.1.1142").And.Contain("/opt/costas");
        bar.OldCopyTip.Should().Contain("password");
    }

    [Fact]
    public async Task FindOldDebAsync_NotInstalled_NoBar()
    {
        var (updates, bar) = Bar();
        using var _ = updates;

        await updates.FindOldDebAsync(_ => OldDebInstall.FindAsync(new FakeSystem { Installed = false }.Run));

        updates.OldCopy.Should().BeNull();
        bar.OldCopyVisible.Should().BeFalse();
    }

    [Fact]
    public async Task FindOldDebAsync_LookupFails_NoBarNoCrash()
    {
        var (updates, bar) = Bar();
        using var _ = updates;

        await updates.FindOldDebAsync(_ => throw new IOException("disk"));

        updates.OldCopy.Should().BeNull();
        bar.OldCopyVisible.Should().BeFalse();
    }

    [Fact]
    public async Task RemoveOldCopy_Deb_RunsPkexecAndBarGoes()
    {
        var (updates, bar) = Bar();
        using var _ = updates;
        var sys = new FakeSystem();
        await updates.FindOldDebAsync(_ => OldDebInstall.FindAsync(sys.Run));

        await bar.RemoveOldCopyCommand.ExecuteAsync(null);

        sys.Calls.Should().Contain("pkexec dpkg -r costas");
        updates.OldCopy.Should().BeNull();
        bar.OldCopyVisible.Should().BeFalse();
        bar.OldCopyDetail.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveOldCopy_DebPromptCancelled_BarStaysAndSaysWhy()
    {
        var (updates, bar) = Bar();
        using var _ = updates;
        var sys = new FakeSystem { Pkexec = new CommandResult(126, string.Empty) };
        await updates.FindOldDebAsync(_ => OldDebInstall.FindAsync(sys.Run));

        await bar.RemoveOldCopyCommand.ExecuteAsync(null);

        bar.OldCopyVisible.Should().BeTrue("it can be tried again");
        bar.OldCopyDetail.Should().Be("Not removed: the password prompt was cancelled.");
        bar.OldCopyBusy.Should().BeFalse();
    }

    [Fact]
    public async Task RemoveOldCopy_DebWhileRunning_SaysPasswordAndRunsOnce()
    {
        var (updates, bar) = Bar();
        using var _ = updates;
        var release = new TaskCompletionSource<string?>();
        var runs = 0;
        updates.RemoveOldCopy = _ =>
        {
            runs++;
            return release.Task;
        };
        await updates.FindOldDebAsync(_ => OldDebInstall.FindAsync(new FakeSystem().Run));

        var first = bar.RemoveOldCopyCommand.ExecuteAsync(null);
        bar.OldCopyDetail.Should().Be("Removing; Linux asks for your password…");
        var second = bar.RemoveOldCopyCommand.ExecuteAsync(null);
        release.SetResult(null);
        await first;
        await second;

        runs.Should().Be(1);
    }
}
