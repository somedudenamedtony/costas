// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.App.Engine;
using Ft8Client.App.Remote;
using Ft8Client.Audio.Backends;
using Ft8Client.Audio.Timing;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Remote;
using Ft8Client.Core.Time;
using Ft8Client.Core.Transmit;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>
/// The rows of the transmit fault matrix (docs/04-domain-logic.md) that had no session-level test: each fault during
/// an over drops PTT, says why where the operator needs to know, and nothing is keyed again on its own. Simulated rig
/// and null audio only; time moves on a ManualClock.
/// </summary>
public class TransmitFaultMatrixTests
{
    // Even slots are the DX station's; I send in the odd ones.
    private static readonly DateTime T0 = new(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc);

    private static DateTime Slot(int n) => T0.AddSeconds(15 * n);

    private sealed class Station
    {
        public readonly ManualClock Clock = new(T0.AddSeconds(-1));
        public readonly ScriptDecoder Decoder = new();
        public readonly SimulatedRig Radio;
        public readonly Transmitter Tx;
        public readonly Session Session;
        public readonly SlotClock Slots;
        public readonly List<string> Sent = [];
        public Func<Task>? EachTick;

        public Station(ContactSettings? contact = null, TxMeterReading? meters = null)
        {
            var freqs = ReferenceData.LoadFrequencies();
            Radio = new SimulatedRig(Clock);
            if (meters is { } m) Radio.TxMeters = m;
            Tx = new Transmitter(Radio, new NullAudioOutput { Now = () => Clock.UtcNow }, Clock, freqs);
            var config = new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40", FixedTxOffsetHz = 1500, Contact = contact ?? new ContactSettings() };
            Session = new Session(config, Decoder, new SilentSource(), Tx, Clock, ReferenceData.LoadCountries(), freqs);
            Session.Transmitting += (tx, _) =>
            {
                lock (Sent) Sent.Add(tx.Plan.Message);
            };
            Slots = new SlotClock(Clock, Mode.Ft8);
            Slots.Event += Session.OnSlotEvent;
            Slots.Poll();
        }

        public int PttOnCount => Radio.PttLog.Count(p => p.On);

        public async Task RunUntilAsync(DateTime end)
        {
            var nextTick = Clock.UtcNow;
            while (Clock.UtcNow < end)
            {
                Clock.Advance(TimeSpan.FromMilliseconds(10));
                Slots.Poll();
                Tx.Poll();
                await Session.DecodeIdle;
                if (EachTick is not null && Clock.UtcNow >= nextTick)
                {
                    nextTick = Clock.UtcNow + TimeSpan.FromSeconds(1);
                    await EachTick();
                }
            }
        }

        // Runs until the condition holds, or fails at the deadline (in station time, not wall-clock time).
        public async Task RunUntilAsync(Func<bool> condition, DateTime deadline, string what)
        {
            while (!condition())
            {
                Clock.UtcNow.Should().BeBefore(deadline, what);
                await RunUntilAsync(Clock.UtcNow.AddMilliseconds(10));
            }
        }

        // ZL2RPA calls CQ, I call, it sends my report, and my R-report is on the air in slot 3.
        public async Task ReachMyReportAsync()
        {
            Decoder.Script(Slot(0), "CQ ZL2RPA RF70");
            await RunUntilAsync(Slot(0).AddSeconds(14.8));
            Session.CallStation("ZL2RPA").Should().BeTrue();
            Decoder.Script(Slot(2), "W7LIT ZL2RPA -05");
            await RunUntilAsync(Slot(3).AddSeconds(5));
            Tx.Transmitting.Should().BeTrue();
            Radio.Ptt.Should().BeTrue();
        }
    }

    [Fact]
    public async Task SetDial_RadioTurnedToAnotherBandDuringTransmission_ReleasesPttAndKeysNothingMore()
    {
        // Follow the radio: while on the air the poll reads the dial alone and hands it to SetDial, so a band change on
        // the radio's own knob reaches the session as a dial outside the band being transmitted on.
        var s = new Station();
        await s.ReachMyReportAsync();
        var keyed = s.PttOnCount;

        s.Session.SetDial(7_074_000);
        await s.RunUntilAsync(Slot(3).AddSeconds(5.5));

        s.Tx.Transmitting.Should().BeFalse();
        s.Radio.Ptt.Should().BeFalse();
        s.Session.Snapshot.Fault.Should().NotBeNullOrEmpty("the operator is told why the transmission stopped");

        // The DX answers my report: nothing goes out on the new band without a new click.
        s.Decoder.Script(Slot(4), "W7LIT ZL2RPA RR73");
        await s.RunUntilAsync(Slot(6).AddSeconds(14));
        s.PttOnCount.Should().Be(keyed);
    }

    [Fact]
    public async Task PlanTransmission_WatchdogExpiresDuringAnOver_OverEndsNormallyAndNothingIsKeyedAgain()
    {
        // A one-minute watchdog and a CQ nobody answers. The last click comes 3 s into a CQ over, so the watchdog runs
        // out 3 s into the CQ over two cycles later (CQ goes out every other slot: 60 s is exactly two cycles).
        var s = new Station(new ContactSettings { WatchdogMinutes = 1 });
        await s.RunUntilAsync(Slot(0).AddSeconds(14.8));
        s.Session.ToggleCq();
        await s.RunUntilAsync(() => s.Radio.Ptt, Slot(4), "CQ goes on the air");
        await s.RunUntilAsync(s.Clock.UtcNow.AddSeconds(3));
        s.Session.Activity();
        var expiry = s.Clock.UtcNow.AddMinutes(1);

        await s.RunUntilAsync(expiry);
        s.Tx.Transmitting.Should().BeTrue("a CQ over is on the air when the watchdog runs out");
        var keyed = s.PttOnCount;
        await s.RunUntilAsync(expiry.AddMinutes(2));

        s.Radio.Ptt.Should().BeFalse("the over that was on the air ended at its normal time");
        s.PttOnCount.Should().Be(keyed, "nothing is keyed after the watchdog runs out");
        s.Radio.PttLog.Last().On.Should().BeFalse();
        s.Session.Snapshot.Contact.Should().BeNull();
    }

    [Fact]
    public async Task TickAsync_PhoneInControlGoesSilentDuringAnOver_PttDropsWithinTheLinkTimeoutAndSaysWhy()
    {
        var s = new Station();
        var remote = new RemoteControl(s.Session, s.Clock, new DeviceTokens(), _ => { });
        var heartbeats = true;
        var lastHeard = DateTime.MinValue;
        s.EachTick = async () =>
        {
            // The phone pings once a second until it goes silent; the app checks its link once a second.
            if (heartbeats)
            {
                await remote.HandleAsync("phone", new RemoteCommand("ping"));
                lastHeard = s.Clock.UtcNow;
            }
            await remote.TickAsync();
        };
        s.Decoder.Script(Slot(0), "CQ ZL2RPA RF70");
        s.Decoder.Script(Slot(2), "W7LIT ZL2RPA -05");
        await s.RunUntilAsync(Slot(0).AddSeconds(14.8));

        // The phone calls ZL2RPA, which takes control, and keeps pinging until 5 s into slot 2. Fifteen seconds of
        // silence from there runs out in the middle of my R-report over in slot 3.
        await remote.HandleAsync("phone", new RemoteCommand("call", "ZL2RPA"));
        remote.Lease.Holder.Should().Be("phone");
        await s.RunUntilAsync(Slot(2).AddSeconds(5));
        heartbeats = false;
        var lost = lastHeard + ControlLease.LinkTimeout;
        await s.RunUntilAsync(() => s.Radio.Ptt, lost, "my R-report goes on the air in slot 3 while the phone is still in time");

        await s.RunUntilAsync(() => !s.Radio.Ptt, lost + TimeSpan.FromSeconds(1.5),
            "PTT drops once the phone has been silent for the link timeout (checked once a second)");

        s.Clock.UtcNow.Should().BeOnOrAfter(lost, "the link is not called lost before the timeout");
        s.Clock.UtcNow.Should().BeBefore(Slot(3).AddSeconds(13), "PTT dropped in the middle of the over, not at its end");
        remote.Lease.IsHeld.Should().BeFalse("control goes back to the desk");
        s.Session.Snapshot.Fault.Should().Contain("lost touch with the phone");

        var keyed = s.PttOnCount;
        s.Decoder.Script(Slot(4), "W7LIT ZL2RPA RR73");
        await s.RunUntilAsync(Slot(7));
        s.PttOnCount.Should().Be(keyed, "a halted contact sends nothing more on its own");
    }

    [Fact]
    public async Task SwrTripped_HighSwrHeldDuringAnOver_PttDropsAndSaysWhy()
    {
        var s = new Station(meters: new TxMeterReading(0.1, 3.4, 40));
        var meterTime = new WaitedTimeProvider();
        var monitor = new TxMeterMonitor(s.Tx, () => s.Radio)
        {
            Time = meterTime,
            Settle = TimeSpan.FromMilliseconds(20),
            Interval = TimeSpan.FromMilliseconds(20),
            StopBeforeEnd = TimeSpan.FromMilliseconds(100),
            SwrStopAt = () => SwrGuard.DefaultLimit,
        };
        var tripped = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
        // As AppHost wires it: a trip halts the session with the reason on the status line.
        monitor.SwrTripped += swr =>
        {
            tripped.TrySetResult(swr);
            _ = s.Session.HaltAsync(SwrGuard.StopText(swr));
        };

        s.Decoder.Script(Slot(0), "CQ ZL2RPA RF70");
        await s.RunUntilAsync(Slot(0).AddSeconds(14.8));
        s.Session.CallStation("ZL2RPA").Should().BeTrue();
        var audioStarted = false;
        s.Tx.Started += (_, _) => audioStarted = true;
        await s.RunUntilAsync(() => audioStarted, Slot(2), "my call goes out in slot 1");
        s.Radio.Ptt.Should().BeTrue();
        var overEnds = s.Clock.UtcNow.AddSeconds(12);

        // The station clock stands still while the monitor reads the meters (its own time moves as it waits), as the
        // over would be on the air for those readings.
        (await tripped.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).Should().Be(3.4);
        await s.RunUntilAsync(() => !s.Radio.Ptt, overEnds, "PTT drops during the over, before its normal end");

        s.Tx.Transmitting.Should().BeFalse();
        s.Session.Snapshot.Fault.Should().Be(SwrGuard.StopText(3.4));
        var keyed = s.PttOnCount;
        s.Decoder.Script(Slot(2), "W7LIT ZL2RPA -05");
        await s.RunUntilAsync(Slot(6));
        s.PttOnCount.Should().Be(keyed, "nothing goes out again until the operator acts");
        await monitor.Idle;
    }

    private sealed class ScriptDecoder : IDecoder
    {
        private readonly Dictionary<DateTime, string[]> _script = [];

        public void Script(DateTime slot, params string[] lines)
        {
            lock (_script) _script[slot] = lines;
        }

        public Task<DecodeResult> DecodeAsync(SlotAudio slot, DecodeContext ctx, CancellationToken ct)
        {
            string[] lines;
            lock (_script) lines = _script.GetValueOrDefault(slot.SlotStartUtc) ?? [];
            var decodes = lines.Select((l, i) => new Decode(slot.SlotStartUtc, -10, 0.1, 800 + 300 * i, l, false)).ToList();
            return Task.FromResult(new DecodeResult(decodes, TimeSpan.FromSeconds(0.1), DecodeStatus.Ok));
        }
    }

    private sealed class SilentSource : ISlotSource
    {
        public void BeginSlot(DateTime slotStartUtc, Mode mode)
        {
        }

        public void CancelSlot()
        {
        }

        public SlotAudio? Cutoff(DateTime slotStartUtc, Mode mode) => new(slotStartUtc, mode, new short[16]);
    }
}
