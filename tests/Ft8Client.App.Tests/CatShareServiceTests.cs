// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Net;
using System.Net.Sockets;
using Ft8Client.App.Services;
using Ft8Client.Data.Settings;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>Settings › Other programs › Share the radio: the port opens, moves and closes with the settings.</summary>
public sealed class CatShareServiceTests
{
    private static readonly IRig NoHamlib = new VoxRig(14_074_000);

    private static CatShareOptions On(int port = 0, bool lan = false) => new() { Enabled = true, Port = port, AllowLan = lan };

    [Fact]
    public async Task ApplyAsync_Off_NoPortAndStatusOff()
    {
        await using var share = new CatShareService(null, () => NoHamlib);

        await share.ApplyAsync(new CatShareOptions());

        share.Running.Should().BeFalse();
        share.Status.Should().Be("Off.");
    }

    [Fact]
    public async Task ApplyAsync_OnWithoutAHamlibRadio_PortOpenAndSaysNothingToShare()
    {
        await using var share = new CatShareService(null, () => NoHamlib);
        var changed = 0;
        share.StatusChanged += () => Interlocked.Increment(ref changed);

        await share.ApplyAsync(On());

        share.Running.Should().BeTrue();
        share.Port.Should().BeGreaterThan(0);
        share.Status.Should().Contain($"Port {share.Port} is open").And.Contain("this computer only").And.Contain("nothing to share");
        changed.Should().Be(1);
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, share.Port!.Value, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ApplyAsync_Lan_StatusSaysNetwork()
    {
        await using var share = new CatShareService(null, () => NoHamlib);

        await share.ApplyAsync(On(lan: true));

        share.Status.Should().Contain("local network");
    }

    [Fact]
    public async Task ApplyAsync_TurnedOff_PortClosed()
    {
        await using var share = new CatShareService(null, () => NoHamlib);
        await share.ApplyAsync(On(QuietPort()));
        var port = share.Port!.Value;

        await share.ApplyAsync(new CatShareOptions { Enabled = false, Port = port });

        share.Running.Should().BeFalse();
        share.Status.Should().Be("Off.");
        using var again = new TcpListener(IPAddress.Loopback, port);
        again.Start();
        again.Stop();
    }

    [Fact]
    public async Task ApplyAsync_PortInUse_MovesUpAndSaysWhereToPointTheLogger()
    {
        var (taken, others) = Occupy(1);
        await using var share = new CatShareService(null, () => NoHamlib);

        await share.ApplyAsync(On(taken));

        share.Running.Should().BeTrue("another radio window on the same port moves this one up");
        share.Port.Should().Be(taken + 1);
        share.Status.Should().Contain($"Port {taken} was in use").And.Contain($"port {taken + 1}");
        foreach (var o in others) o.Stop();
    }

    [Fact]
    public async Task ApplyAsync_EveryPortTried_InUse_StatusSaysSoAndTurningOffClearsIt()
    {
        var (taken, others) = Occupy(CatShareService.PortsTried);
        await using var share = new CatShareService(null, () => NoHamlib);

        await share.ApplyAsync(On(taken));

        share.Running.Should().BeFalse();
        share.Status.Should().Contain($"Port {taken} is already in use");
        await share.ApplyAsync(new CatShareOptions());
        share.Status.Should().Be("Off.");
        foreach (var o in others) o.Stop();
    }

    [Fact]
    public async Task ApplyAsync_MovedUp_AnotherSettingsSave_StaysPut()
    {
        var (taken, others) = Occupy(1);
        await using var share = new CatShareService(null, () => NoHamlib);
        await share.ApplyAsync(On(taken));
        foreach (var o in others) o.Stop();

        await share.ApplyAsync(On(taken));

        share.Port.Should().Be(taken + 1, "a connected logger is not cut off by an unrelated settings change");
    }

    [Fact]
    public async Task ApplyAsync_MovedUp_PortChangedToAFreeOne_NoteGone()
    {
        var (taken, others) = Occupy(1);
        await using var share = new CatShareService(null, () => NoHamlib);
        await share.ApplyAsync(On(taken));

        await share.ApplyAsync(On(0));

        share.Status.Should().NotContain("was in use");
        foreach (var o in others) o.Stop();
    }

    // A free loopback port below every system's automatic range (Linux hands out 32768 and up, Windows and macOS 49152
    // and up). The tests that close a port and then open it again to prove it was freed use one: a port 0 from the
    // automatic range could be given to a test in another class, running in parallel, between the two.
    private static int QuietPort()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var port = Random.Shared.Next(10000, 20000);
            try
            {
                using var probe = new TcpListener(IPAddress.Loopback, port);
                probe.Start();
                probe.Stop();
                return port;
            }
            catch (SocketException)
            {
                // Taken: try another.
            }
        }
        throw new InvalidOperationException("No free port found below the automatic range.");
    }

    // Holds count ports in a row on loopback, with the one after them free, and returns the first.
    private static (int First, List<TcpListener> Held) Occupy(int count)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var start = Random.Shared.Next(20000, 60000);
            var held = new List<TcpListener>();
            try
            {
                for (var p = start; p < start + count; p++)
                {
                    var l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    held.Add(l);
                }
                using var probe = new TcpListener(IPAddress.Loopback, start + count);
                probe.Start();
                probe.Stop();
                return (start, held);
            }
            catch (SocketException)
            {
                foreach (var l in held) l.Stop();
            }
        }
        throw new InvalidOperationException("No free run of ports found.");
    }

    [Fact]
    public async Task ApplyAsync_SameSettingsAgain_KeepsTheSamePort()
    {
        await using var share = new CatShareService(null, () => NoHamlib);
        await share.ApplyAsync(On());
        var port = share.Port!.Value;
        await share.ApplyAsync(On(port));
        var changed = 0;
        share.StatusChanged += () => Interlocked.Increment(ref changed);

        await share.ApplyAsync(On(port));

        share.Port.Should().Be(port);
        changed.Should().Be(0, "nothing changed");
    }

    [Fact]
    public async Task ApplyAsync_PortChanged_MovesToTheNewPort()
    {
        await using var share = new CatShareService(null, () => NoHamlib);
        await share.ApplyAsync(On(QuietPort()));
        var first = share.Port!.Value;
        var free = QuietPort();
        while (free == first) free = QuietPort();

        await share.ApplyAsync(On(free));

        share.Port.Should().Be(free);
        using var again = new TcpListener(IPAddress.Loopback, first);
        again.Start();
        again.Stop();
    }

    [Fact]
    public async Task DisposeAsync_Running_ClosesPortAndLaterApplyDoesNothing()
    {
        var share = new CatShareService(null, () => NoHamlib);
        await share.ApplyAsync(On(QuietPort()));
        var port = share.Port!.Value;

        await share.DisposeAsync();
        await share.ApplyAsync(On(port));

        share.Running.Should().BeFalse();
        using var again = new TcpListener(IPAddress.Loopback, port);
        again.Start();
        again.Stop();
    }

    [Fact]
    public void Start_NoSettings_Throws()
    {
        var share = new CatShareService(null, () => NoHamlib);

        share.Invoking(s => s.Start()).Should().Throw<InvalidOperationException>();
    }
}
