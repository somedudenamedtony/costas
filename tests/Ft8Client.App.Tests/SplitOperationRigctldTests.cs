// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Net.Sockets;
using Ft8Client.App.Engine;
using Ft8Client.Audio.Backends;
using Ft8Client.Audio.Timing;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Processes;
using Ft8Client.Core.Time;
using Ft8Client.Core.Transmit;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Settings;
using Ft8Client.Rig;
using Ft8Client.Rig.Find;

namespace Ft8Client.App.Tests;

/// <summary>
/// Split operation end to end against Hamlib's own rigctld with its dummy radio (model 1), so the commands Costas sends
/// are the ones real Hamlib accepts and the radio state they leave is read back from rigctld itself, not from Costas.
/// Skipped where rigctld is not installed (Linux CI installs it).
/// </summary>
public class SplitOperationRigctldTests
{
    private const long Dial = 14_074_000;
    private static readonly DateTime Slot = new(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc);

    /// <summary>What rigctld reports, asked over its own TCP port.</summary>
    private sealed record Seen(bool Split, string TxVfo, long TxHz, string TxMode, long Hz, string Mode, bool Ptt);

    [Fact]
    public async Task Rig_RealRigctld_VfoBSetInTheReceiveModeBeforePttAndSplitOffAfter()
    {
        var (edges, onAir, after, played, faults) = await RunOver(SplitOperations.Rig, offsetHz: 500);

        var keying = edges.First(e => e.On).State;
        keying.Should().Be(new Seen(true, "VFOB", Dial - 1000, "PKTUSB", Dial, "PKTUSB", false),
            "split, VFO B's frequency and its mode are all set before PTT, and the receive VFO is untouched");
        onAir.Should().Be(keying with { Ptt = true }, "keyed on VFO B with nothing changed while on the air");
        var released = edges.First(e => !e.On).State;
        released.Ptt.Should().BeFalse();
        released.Split.Should().BeTrue("split is turned off only after PTT is released");
        after.Split.Should().BeFalse();
        (after.Hz, after.Mode, after.Ptt).Should().Be((Dial, "PKTUSB", false));
        played.Should().Be(1);
        faults.Should().BeEmpty();
    }

    [Fact]
    public async Task FakeIt_RealRigctld_DialMovedBeforePttAndPutBackAfter()
    {
        var (edges, onAir, after, played, faults) = await RunOver(SplitOperations.FakeIt, offsetHz: 2799);

        var keying = edges.First(e => e.On).State;
        (keying.Hz, keying.Mode, keying.Split, keying.Ptt).Should().Be((Dial + 1000, "PKTUSB", false, false),
            "the dial moves before PTT and split is never used");
        onAir.Should().Be(keying with { Ptt = true }, "keyed on the moved dial with nothing changed while on the air");
        var released = edges.First(e => !e.On).State;
        (released.Hz, released.Ptt).Should().Be((Dial + 1000, false), "the dial is put back only after PTT is released");
        (after.Hz, after.Mode, after.Split, after.Ptt).Should().Be((Dial, "PKTUSB", false, false));
        played.Should().Be(1);
        faults.Should().BeEmpty();
    }

    private static async Task<(List<(bool On, Seen State)> Edges, Seen OnAir, Seen After, int Played, List<string> Faults)> RunOver(string operation, int offsetHz)
    {
        var exe = HamlibModels.Find("rigctld", null);
        Assert.SkipWhen(exe is null, "rigctld is not installed.");
        var ct = TestContext.Current.CancellationToken;
        await using var rigctld = await RigctldRig.StartAsync(new RigctldOptions(exe!, 1, null, null), NullProcessGuard.Instance, SystemClock.Instance, ct);
        await rigctld.SetFrequencyAsync(Dial, ct);
        await rigctld.SetModeAsync(RigMode.PktUsb, ct);
        var port = rigctld.ListenPort ?? throw new InvalidOperationException("rigctld is not listening.");

        var radio = new InFlightRig(rigctld);
        var rigFaults = new List<string>();
        rigctld.Faulted += (_, f) =>
        {
            lock (rigFaults) rigFaults.Add(f.Message);
        };
        var clock = new ManualClock(Slot.AddSeconds(-1));
        var output = new NullAudioOutput { Now = () => clock.UtcNow };
        var tx = new Transmitter(radio, output, clock, ReferenceData.LoadFrequencies());
        var faults = new List<string>();
        tx.Fault += f =>
        {
            lock (faults) faults.Add(f);
        };
        // rigctld's own view the moment PTT is about to go on (true) or has just gone off (false).
        var edges = new List<(bool On, Seen State)>();
        tx.PttChanged += on =>
        {
            // Counted as a radio command, so simulated time waits for the answer and for what Costas sends after it.
            var seen = radio.While(() => Ask(port));
            lock (edges) edges.Add((on, seen));
        };
        var slots = new SlotClock(clock, Mode.Ft8);
        slots.Event += tx.OnSlotEvent;
        slots.Poll();

        var guard = new TxGuardInput("20m", Dial, 0, 2.0, null, true) { SplitOperation = operation };
        tx.Prepare(new TxPlan(Slot, "CQ W7LIT DN40", null, null), Mode.Ft8, offsetHz, guard, out var refusal).Should().NotBeNull(refusal);
        await radio.Idle();

        // Simulated time a millisecond at a time; every radio command finishes (for real, over TCP) before time moves on.
        // Between one command's answer and the next command Costas sends there is a moment with none outstanding, and on
        // a busy machine that moment can outlast Idle's quiet check. So once keying has begun, time also stands still
        // until the radio has answered PTT-on: otherwise simulated seconds pass in that gap and Costas rightly gives up
        // on a radio that "did not answer the transmit command within 2 s".
        var end = clock.UtcNow + TimeSpan.FromSeconds(16);
        Seen? onAir = null;
        while (clock.UtcNow < end)
        {
            clock.Advance(TimeSpan.FromMilliseconds(1));
            slots.Poll();
            tx.Poll();
            await radio.Idle();
            await KeyingAnswered(tx, radio, ct);
            if (clock.UtcNow == Slot.AddSeconds(5)) onAir = Ask(port);
        }

        // The last steps (PTT released, then the radio put back) may still be finishing: wait for them, not for a time.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (EdgeCount(edges) < 2 || Ask(port) is not { Split: false, Hz: Dial, Ptt: false })
        {
            if (DateTime.UtcNow > deadline) break;
            await Task.Delay(10, ct);
        }
        lock (rigFaults) faults.AddRange(rigFaults);
        lock (edges) edges.Select(e => e.On).Should().Equal([true, false], "PTT goes on once and off once (faults: {0})", string.Join(" | ", faults));
        return (edges, onAir!, Ask(port), output.Played.Count, faults);
    }

    // Waits, in real time, until the radio has answered PTT-on, or the transmission has ended without it (a fault Costas
    // reports, which the test then shows). Returns at once before keying has begun.
    private static async Task KeyingAnswered(Transmitter tx, InFlightRig radio, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (tx.Transmitting && !radio.PttOnAnswered.IsCompleted)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The radio did not answer PTT-on.");
            await Task.Delay(1, ct);
        }
    }

    private static int EdgeCount(List<(bool On, Seen State)> edges)
    {
        lock (edges) return edges.Count;
    }

    // Asks rigctld directly on a connection of its own: split and transmit VFO, transmit frequency and mode, receive
    // frequency and mode, PTT. Blocking on purpose: it runs inside the PTT edge, before Costas sends anything more.
    // Hamlib's rigctld (4.5.5 at least) drops a few in a hundred connections it has just accepted before reading from
    // them, as RigctldClient also allows for: every question here is a read, so it is simply asked again on a new one.
    private static Seen Ask(int port)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return AskOnce(port);
            }
            catch (DroppedException) when (attempt < 3)
            {
            }
        }
    }

    /// <summary>rigctld closed a fresh connection before answering anything on it.</summary>
    private sealed class DroppedException(string message) : IOException(message);

    private static Seen AskOnce(int port)
    {
        var answered = false;
        using var client = new TcpClient();
        client.ReceiveTimeout = client.SendTimeout = 10_000;
        client.Connect("127.0.0.1", port);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        using var writer = new StreamWriter(stream) { NewLine = "\n", AutoFlush = true };
        string[] Lines(string command, int count)
        {
            writer.WriteLine(command);
            var lines = new string[count];
            for (var i = 0; i < count; i++)
            {
                string? line;
                try
                {
                    line = reader.ReadLine();
                }
                catch (IOException ex) when (!answered)
                {
                    throw new DroppedException($"rigctld reset the connection after '{command}': {ex.Message}");
                }
                if (line is null)
                {
                    if (!answered) throw new DroppedException($"rigctld closed the connection after '{command}'.");
                    throw new IOException($"rigctld closed the connection after '{command}'.");
                }
                answered = true;
                if (line.StartsWith("RPRT ", StringComparison.Ordinal)) throw new IOException($"rigctld refused '{command}': {line}");
                lines[i] = line;
            }
            return lines;
        }
        var split = Lines("s", 2);
        var txHz = Lines("i", 1);
        var txMode = Lines("x", 2);
        var hz = Lines("f", 1);
        var mode = Lines("m", 2);
        var ptt = Lines("t", 1);
        return new Seen(split[0] == "1", split[1], long.Parse(txHz[0], System.Globalization.CultureInfo.InvariantCulture), txMode[0],
            long.Parse(hz[0], System.Globalization.CultureInfo.InvariantCulture), mode[0], ptt[0] == "1");
    }

    /// <summary>Passes every call to rigctld and keeps count of the ones not yet answered, so the test can wait for them.</summary>
    private sealed class InFlightRig(RigctldRig inner) : IRig
    {
        private int _inFlight;
        private readonly TaskCompletionSource _pttOnAnswered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Completes once rigctld has answered a PTT-on command (or it failed, so Costas has its answer).</summary>
        public Task PttOnAnswered => _pttOnAnswered.Task;

        // Waits until no command is outstanding, and stays so across several yields so a continuation that is about to
        // send the next command gets to start it first.
        public async Task Idle()
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            var quiet = 0;
            while (quiet < 20)
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("A radio command did not finish.");
                quiet = Volatile.Read(ref _inFlight) == 0 ? quiet + 1 : 0;
                await Task.Yield();
            }
        }

        public T While<T>(Func<T> work)
        {
            Interlocked.Increment(ref _inFlight);
            try { return work(); }
            finally { Interlocked.Decrement(ref _inFlight); }
        }

        private async Task<T> Track<T>(Task<T> call)
        {
            try { return await call.ConfigureAwait(false); }
            finally { Interlocked.Decrement(ref _inFlight); }
        }

        private async Task Track(Task call)
        {
            try { await call.ConfigureAwait(false); }
            finally { Interlocked.Decrement(ref _inFlight); }
        }

        private Task<T> Call<T>(Func<Task<T>> call)
        {
            Interlocked.Increment(ref _inFlight);
            return Track(call());
        }

        private Task Call(Func<Task> call)
        {
            Interlocked.Increment(ref _inFlight);
            return Track(call());
        }

        public string Name => inner.Name;
        public event EventHandler<RigFault>? Faulted
        {
            add => inner.Faulted += value;
            remove => inner.Faulted -= value;
        }
        public Task<RigState> GetStateAsync(CancellationToken ct) => Call(() => inner.GetStateAsync(ct));
        public Task<long> GetFrequencyAsync(CancellationToken ct) => Call(() => inner.GetFrequencyAsync(ct));
        public Task SetFrequencyAsync(long hz, CancellationToken ct) => Call(() => inner.SetFrequencyAsync(hz, ct));
        public Task SetModeAsync(RigMode mode, CancellationToken ct) => Call(() => inner.SetModeAsync(mode, ct));
        public async Task SetPttAsync(bool on, CancellationToken ct)
        {
            try
            {
                await Call(() => inner.SetPttAsync(on, ct)).ConfigureAwait(false);
            }
            finally
            {
                if (on) _pttOnAnswered.TrySetResult();
            }
        }
        public Task ReleasePttForExitAsync(CancellationToken ct) => Call(() => inner.ReleasePttForExitAsync(ct));
        public Task<TxMeterReading> ReadTxMetersAsync(CancellationToken ct) => Call(() => inner.ReadTxMetersAsync(ct));
        public Task<bool?> ReadPttAsync(CancellationToken ct) => Call(() => inner.ReadPttAsync(ct));
        public Task<int?> ReadPowerWattsAsync(CancellationToken ct) => Call(() => inner.ReadPowerWattsAsync(ct));
        public Task<RigPower?> ReadPowerAsync(CancellationToken ct) => Call(() => inner.ReadPowerAsync(ct));
        public Task<RigPower?> SetPowerWattsAsync(int watts, CancellationToken ct) => Call(() => inner.SetPowerWattsAsync(watts, ct));
        public Task<bool> StartTunerAsync(CancellationToken ct) => Call(() => inner.StartTunerAsync(ct));
        public Task<double?> ReadPowerLevelAsync(CancellationToken ct) => Call(() => inner.ReadPowerLevelAsync(ct));
        public Task<bool> SetPowerLevelAsync(double level, CancellationToken ct) => Call(() => inner.SetPowerLevelAsync(level, ct));
        public Task<bool?> ReadSpeechProcessorAsync(CancellationToken ct) => Call(() => inner.ReadSpeechProcessorAsync(ct));
        public Task<IReadOnlyList<RigControlValue>> ReadControlsAsync(CancellationToken ct) => Call(() => inner.ReadControlsAsync(ct));
        public Task<bool> SetControlAsync(RigControl control, int value, CancellationToken ct) => Call(() => inner.SetControlAsync(control, value, ct));
        public Task SetSplitAsync(bool on, long txHz, CancellationToken ct) => Call(() => inner.SetSplitAsync(on, txHz, ct));
        public Task SetSplitModeAsync(string mode, CancellationToken ct) => Call(() => inner.SetSplitModeAsync(mode, ct));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask; // the test disposes rigctld itself
    }
}
