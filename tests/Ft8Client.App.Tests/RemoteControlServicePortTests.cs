// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using System.Net.Sockets;
using Ft8Client.App.Remote;

namespace Ft8Client.App.Tests;

/// <summary>The phone page moves up a port when its own is taken, for example by another radio window.</summary>
public sealed class RemoteControlServicePortTests
{
    private static async Task<RemoteControlService> StartedAsync(MqttStation station)
    {
        var service = new RemoteControlService(station.Session, station.Settings, station.Secrets, station.Clock);
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Changed += () =>
        {
            if (service.Running || service.Problem is not null) settled.TrySetResult();
        };
        service.Start();
        await settled.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        return service;
    }

    // Holds count ports in a row on every address, with the one after them free, and returns the first.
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
                    var l = TcpListener.Create(p);
                    l.Start();
                    held.Add(l);
                }
                var probe = TcpListener.Create(start + count);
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
    public async Task Start_PortTaken_ServesOnTheNextAndSaysSo()
    {
        var (taken, held) = Occupy(1);
        await using var station = new MqttStation(null, configure: s =>
        {
            s.Remote.Enabled = true;
            s.Remote.Port = taken;
        });
        await using var service = await StartedAsync(station);

        service.Running.Should().BeTrue();
        service.ListeningPort.Should().Be(taken + 1);
        service.Problem.Should().BeNull();
        service.PortNote.Should().Contain($"Port {taken} is in use").And.Contain($"port {taken + 1}");
        service.Urls().Should().OnlyContain(u => u.EndsWith($":{taken + 1}/", StringComparison.Ordinal) || u.Contains($":{taken + 1}", StringComparison.Ordinal));
        foreach (var l in held) l.Stop();
    }

    [Fact]
    public async Task Start_PortFree_ServesThereWithNoNote()
    {
        var (free, held) = Occupy(0);
        await using var station = new MqttStation(null, configure: s =>
        {
            s.Remote.Enabled = true;
            s.Remote.Port = free;
        });
        await using var service = await StartedAsync(station);

        service.ListeningPort.Should().Be(free);
        service.PortNote.Should().BeNull();
        held.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_EveryPortTriedTaken_NotServedAndSaysWhy()
    {
        var (taken, held) = Occupy(RemoteControlService.PortsTried);
        await using var station = new MqttStation(null, configure: s =>
        {
            s.Remote.Enabled = true;
            s.Remote.Port = taken;
        });
        await using var service = await StartedAsync(station);

        service.Running.Should().BeFalse();
        service.ListeningPort.Should().BeNull();
        service.Problem.Should().Contain($"Port {taken} is in use");
        foreach (var l in held) l.Stop();
    }
}
