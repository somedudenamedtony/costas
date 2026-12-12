// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Processes;
using Ft8Client.Core.Time;
using Ft8Client.Rig;
using Ft8Client.Rig.DxLab;
using Ft8Client.Tests.Shared;

namespace Ft8Client.Rig.Tests;

/// <summary>
/// The quick PTT release when Costas is about to end on an error nothing caught (Sentry COSTAS-F): nothing sent when the
/// radio was never keyed, otherwise "T 0" over a connection that no other command can be holding.
/// </summary>
public sealed class RigExitReleaseTests
{
    private sealed class FakeRigctld : IDisposable
    {
        private readonly string _dir = Directory.CreateTempSubdirectory("costas-exit-").FullName;

        public FakeRigctld()
        {
            Log = Path.Combine(_dir, "log");
            File.WriteAllText(Log, string.Empty);
            Exe = Path.Combine(_dir, "rigctld");
            ExecutableScript.Copy(Path.Combine(AppContext.BaseDirectory, "Emulators", "flaky_rigctld.py"), Exe);
        }

        public string Exe { get; }

        public string Log { get; }

        public string[] Lines() => File.ReadAllLines(Log);

        // "T 1 @3" -> 3: the connection the command came in on.
        public int[] ConnectionsOf(string command) =>
            Lines().Where(l => l.StartsWith(command + " @", StringComparison.Ordinal))
                .Select(l => int.Parse(l[(l.LastIndexOf('@') + 1)..], System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();

        public RigctldOptions Options() => new(Exe, 3073, "/dev/ttyCostasFake", 19200, Config: $"log={Log},connlog=1");

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task ReleasePttForExitAsync_NeverKeyed_SendsNothing()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a Python script run directly.");
        using var fake = new FakeRigctld();
        var ct = TestContext.Current.CancellationToken;
        await using var rig = await RigctldRig.StartAsync(fake.Options(), NullProcessGuard.Instance, SystemClock.Instance, ct);

        await rig.ReleasePttForExitAsync(ct);

        fake.ConnectionsOf("T 0").Should().BeEmpty("a crash while receiving must not wait on a radio that may be what is stuck");
    }

    [Fact]
    public async Task ReleasePttForExitAsync_Keyed_SendsT0OnAConnectionOfItsOwnOnce()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a Python script run directly.");
        using var fake = new FakeRigctld();
        var ct = TestContext.Current.CancellationToken;
        await using var rig = await RigctldRig.StartAsync(fake.Options(), NullProcessGuard.Instance, SystemClock.Instance, ct);
        await rig.SetPttAsync(true, ct);

        await rig.ReleasePttForExitAsync(ct);
        await rig.ReleasePttForExitAsync(ct);

        var keyedOn = fake.ConnectionsOf("T 1").Should().ContainSingle().Subject;
        var releasedOn = fake.ConnectionsOf("T 0").Should().ContainSingle("released once, the second call has nothing to do").Subject;
        releasedOn.Should().NotBe(keyedOn, "the control connection may be stuck on a slow command, holding its lock");
    }

    [Fact]
    public async Task ReleasePttForExitAsync_KeyedAndRigctldHasExited_ThrowsWithoutRestarting()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a Python script run directly.");
        using var fake = new FakeRigctld();
        var ct = TestContext.Current.CancellationToken;
        await using var rig = await RigctldRig.StartAsync(fake.Options(), NullProcessGuard.Instance, SystemClock.Instance, ct);
        // The supervisor's restart waits for the test, so rigctld stays down while the release is tried.
        var restartMayGo = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.RestartWaitForTests = async (delay, token) =>
        {
            await restartMayGo.Task.WaitAsync(token);
            await Task.Delay(delay, token);
        };
        try
        {
            await rig.SetPttAsync(true, ct);
            using (var own = System.Diagnostics.Process.GetProcessById(rig.ProcessIdForTests!.Value))
            {
                own.Kill();
                await own.WaitForExitAsync(ct);
            }
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (rig.ProcessRunning && DateTime.UtcNow < deadline) await Task.Delay(20, ct);
            rig.ProcessRunning.Should().BeFalse();

            var act = () => rig.ReleasePttForExitAsync(ct);

            await act.Should().ThrowAsync<RigException>().WithMessage("*not running*");
            fake.Lines().Count(l => l == "start").Should().Be(1, "the process is ending: there is no time to start rigctld again");
        }
        finally
        {
            restartMayGo.TrySetResult();
        }
    }

    [Fact]
    public async Task ReleasePttForExitAsync_CallerGivesUp_Cancelled()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a Python script run directly.");
        using var fake = new FakeRigctld();
        var ct = TestContext.Current.CancellationToken;
        await using var rig = await RigctldRig.StartAsync(fake.Options(), NullProcessGuard.Instance, SystemClock.Instance, ct);
        await rig.SetPttAsync(true, ct);
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(ct);
        giveUp.Cancel();

        var act = () => rig.ReleasePttForExitAsync(giveUp.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task DxLab_ReleasePttForExitAsync_NeverKeyed_SendsNothing()
    {
        await using var c = new FakeCommander();
        await using var rig = await DxLabCommanderRig.ConnectAsync($"127.0.0.1:{c.Port}", SystemClock.Instance,
            System.Globalization.CultureInfo.InvariantCulture, TestContext.Current.CancellationToken, TimeSpan.FromSeconds(10), pttViaCat: true);

        await rig.ReleasePttForExitAsync(TestContext.Current.CancellationToken);

        c.Commands.Should().NotContain("CmdRX");
    }

    [Fact]
    public async Task DxLab_ReleasePttForExitAsync_Keyed_Unkeys()
    {
        await using var c = new FakeCommander();
        await using var rig = await DxLabCommanderRig.ConnectAsync($"127.0.0.1:{c.Port}", SystemClock.Instance,
            System.Globalization.CultureInfo.InvariantCulture, TestContext.Current.CancellationToken, TimeSpan.FromSeconds(10), pttViaCat: true);
        await rig.SetPttAsync(true, TestContext.Current.CancellationToken);

        await rig.ReleasePttForExitAsync(TestContext.Current.CancellationToken);

        c.Tx.Should().BeFalse();
        c.Commands.Should().Contain("CmdRX");
    }

    [Fact]
    public async Task VoxRig_ReleasePttForExitAsync_Nothing()
    {
        IRig rig = new VoxRig(14_074_000);

        await rig.Invoking(r => r.ReleasePttForExitAsync(TestContext.Current.CancellationToken)).Should().NotThrowAsync();
    }
}
