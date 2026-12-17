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
using Ft8Client.Tests.Shared;

namespace Ft8Client.Rig.Tests;

/// <summary>Rig split through rigctld: the transmit VFO gets its frequency and the receive VFO's mode, or the radio says no.</summary>
public sealed class RigctldSplitTests
{
    private sealed class FakeRigctld : IDisposable
    {
        private readonly string _dir = Directory.CreateTempSubdirectory("costas-split-").FullName;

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

        public RigctldOptions Options(string settings = "") =>
            new(Exe, 3073, "/dev/ttyCostasFake", 19200, Config: $"log={Log}" + (settings.Length > 0 ? "," + settings : string.Empty));

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task SetSplit_OnWithMode_SendsSplitTxFrequencyAndMode()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a Python script run directly.");
        using var fake = new FakeRigctld();
        var ct = TestContext.Current.CancellationToken;
        await using var rig = await RigctldRig.StartAsync(fake.Options(), NullProcessGuard.Instance, SystemClock.Instance, ct);

        await rig.SetSplitAsync(true, 14_073_000, ct);
        await rig.SetSplitModeAsync("PKTUSB", ct);
        await rig.SetSplitAsync(false, 0, ct);

        fake.Lines().Should().ContainInConsecutiveOrder("S 1 VFOB", "I 14073000", "X PKTUSB 0", "S 0 VFOA");
        fake.Lines().Should().NotContain(l => l.StartsWith("T 1", StringComparison.Ordinal), "split commands never key the radio");
    }

    [Fact]
    public async Task SetSplitMode_DriverRefuses_Throws()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a Python script run directly.");
        using var fake = new FakeRigctld();
        var ct = TestContext.Current.CancellationToken;
        await using var rig = await RigctldRig.StartAsync(fake.Options("refusesplitmode=1"), NullProcessGuard.Instance, SystemClock.Instance, ct);

        await rig.Invoking(r => r.SetSplitModeAsync("PKTUSB", ct)).Should().ThrowAsync<RigException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("PKTUSB 0\nT 1")]
    [InlineData("?")]
    public async Task SetSplitMode_ModeIsNotOneWord_ThrowsWithoutSending(string mode)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a Python script run directly.");
        using var fake = new FakeRigctld();
        var ct = TestContext.Current.CancellationToken;
        await using var rig = await RigctldRig.StartAsync(fake.Options(), NullProcessGuard.Instance, SystemClock.Instance, ct);

        await rig.Invoking(r => r.SetSplitModeAsync(mode, ct)).Should().ThrowAsync<RigException>();

        fake.Lines().Should().NotContain(l => l.StartsWith('X') || l.StartsWith("T 1", StringComparison.Ordinal));
    }
}
