// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Engine;
using Ft8Client.Audio.Backends;
using Ft8Client.Audio.Timing;
using Ft8Client.Core;
using Ft8Client.Core.Ft2;
using Ft8Client.Core.Time;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>
/// FT2's late starts, against the simulated radio and a null audio output: a whole message never starts later than
/// 0.4 s after the 0.3 s Tx start, and a later start (a click, or a reply whose decode came late) keeps the message's
/// place in the slot and leaves out at most the measured 0.75 s of it (docs/12-ft2.md, V-FT2-3 and V-FT2-4).
/// </summary>
public class Ft2LateStartTests
{
    // Slot 0 (even): N8WCR calls CQ. I answer in the odd slots.
    private static readonly DateTime CqSlot = new(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc);
    private static readonly TimeSpan SlotLength = ModeInfo.SlotLength(Mode.Ft2);
    private static readonly DateTime MyFirstSlot = CqSlot + SlotLength;
    private static readonly DateTime ReportSlot = CqSlot + 2 * SlotLength;
    private static readonly DateTime MySecondSlot = CqSlot + 3 * SlotLength;
    private static readonly DateTime MyThirdSlot = CqSlot + 5 * SlotLength;
    private static readonly TimeSpan TxStart = TimeSpan.FromMilliseconds(300);
    private const double Message = 2.52;

    private sealed class Rig
    {
        public readonly ManualClock Clock = new(CqSlot.AddSeconds(-1));
        public readonly ScriptedDecoder Decoder = new();
        public readonly Transmitter Tx;
        public readonly Session Session;
        public readonly SlotClock Slots;
        public readonly SimulatedRig Radio;
        public readonly NullAudioOutput Output;
        public readonly List<(string Message, DateTime StartedUtc)> Sent = [];

        public Rig()
        {
            Radio = new SimulatedRig(Clock);
            Output = new NullAudioOutput { Now = () => Clock.UtcNow };
            var freqs = ReferenceData.LoadFrequencies();
            Tx = new Transmitter(Radio, Output, Clock, freqs);
            var config = new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40", Band = "20m", Mode = Mode.Ft2, FixedTxOffsetHz = 1080 };
            Session = new Session(config, Decoder, new SilentSource(), Tx, Clock, ReferenceData.LoadCountries(), freqs);
            Session.Transmitting += (tx, at) => Sent.Add((tx.Plan.Message, at));
            Slots = new SlotClock(Clock, Mode.Ft2);
            Slots.Event += Session.OnSlotEvent;
            Slots.Poll();
        }

        public async Task RunUntilAsync(DateTime end)
        {
            while (Clock.UtcNow < end)
            {
                Clock.Advance(TimeSpan.FromMilliseconds(1));
                Slots.Poll();
                Tx.Poll();
                for (var i = 0; Decoder.Calls < Session.DecodesStarted; i++)
                {
                    if (i > 2000) throw new InvalidOperationException("A decode never reached the decoder.");
                    await Task.Delay(1);
                }
                Decoder.ReleaseDue(Clock.UtcNow);
                for (var i = 0; Session.DecodesApplied < Decoder.Released; i++)
                {
                    if (i > 2000) throw new InvalidOperationException("A decode was never applied.");
                    await Task.Delay(1);
                }
            }
        }

        public double PlayedSeconds(int index) => Output.Played[index].Samples.Length / (double)Output.SampleRate;

        /// <summary>N8WCR's CQ decoded 0.1 s after the cut-off; I call before my slot: my grid goes out on time.</summary>
        public async Task CallN8wcrAsync()
        {
            Decoder.Script(CqSlot, TimeSpan.FromSeconds(0.1), "CQ N8WCR EN81");
            await RunUntilAsync(CqSlot.AddSeconds(3.5));
            Session.CallStation("N8WCR").Should().BeTrue();
            await RunUntilAsync(MyFirstSlot.AddSeconds(3.5));
            var (message, started) = Sent.Should().ContainSingle().Subject;
            message.Should().Be("N8WCR W7LIT DN40");
            started.Should().BeCloseTo(MyFirstSlot + TxStart, TimeSpan.FromMilliseconds(2));
            PlayedSeconds(0).Should().BeApproximately(Message, 0.001, "the whole message");
        }
    }

    [Fact]
    public async Task Call_ClickedBeforeMySlot_WholeMessageAtTheTxStart()
    {
        var r = new Rig();
        await r.CallN8wcrAsync();
        r.Radio.PttLog.Last().On.Should().BeFalse();
        r.Radio.PttLog.Last().TimeUtc.Should().BeBefore(MyFirstSlot + SlotLength, "PTT is released inside the slot");
    }

    [Fact]
    public async Task Call_ClickedJustAfterTxStart_WholeMessageShiftedLater()
    {
        var r = new Rig();
        r.Decoder.Script(CqSlot, TimeSpan.FromSeconds(0.1), "CQ N8WCR EN81");
        await r.RunUntilAsync(MyFirstSlot.AddSeconds(0.4));

        r.Session.CallStation("N8WCR").Should().BeTrue();
        await r.RunUntilAsync(MyFirstSlot + SlotLength);

        var (message, started) = r.Sent.Should().ContainSingle().Subject;
        message.Should().Be("N8WCR W7LIT DN40");
        started.Should().BeCloseTo(MyFirstSlot.AddSeconds(0.6), TimeSpan.FromMilliseconds(2), "after the 0.2 s PTT lead");
        r.PlayedSeconds(0).Should().BeApproximately(Message, 0.001, "audio by 0.7 s: the whole message still decodes");
        r.Radio.PttLog.Last().TimeUtc.Should().BeBefore(MyFirstSlot + SlotLength);
    }

    [Fact]
    public async Task Call_ClickedPastTheWholeMessageLimit_KeepsItsPlaceAndLeavesOutTheStart()
    {
        var r = new Rig();
        r.Decoder.Script(CqSlot, TimeSpan.FromSeconds(0.1), "CQ N8WCR EN81");
        // 0.5 s after the Tx start: within the 0.55 s click limit, past the 0.4 s whole-message limit once the PTT lead is added.
        await r.RunUntilAsync(MyFirstSlot.AddSeconds(0.8));

        r.Session.CallStation("N8WCR").Should().BeTrue();
        await r.RunUntilAsync(MyFirstSlot + SlotLength);

        var (message, started) = r.Sent.Should().ContainSingle().Subject;
        message.Should().Be("N8WCR W7LIT DN40");
        started.Should().BeCloseTo(MyFirstSlot.AddSeconds(1.0), TimeSpan.FromMilliseconds(2));
        r.PlayedSeconds(0).Should().BeApproximately(Message - 0.7, 0.002, "the 0.7 s already past is left out");
        (Message - r.PlayedSeconds(0)).Should().BeLessThanOrEqualTo(Ft2Timing.MaxMissing.TotalSeconds + 0.001);
        r.Radio.PttLog.Last().On.Should().BeFalse();
        r.Radio.PttLog.Last().TimeUtc.Should().BeCloseTo(MyFirstSlot + TxStart + TimeSpan.FromSeconds(Message + 0.1), TimeSpan.FromMilliseconds(3),
            "the message ends where it would have, then the PTT tail");
    }

    [Fact]
    public async Task Call_ClickedPastTheClickLimit_GoesOutInMyNextSlot()
    {
        var r = new Rig();
        r.Decoder.Script(CqSlot, TimeSpan.FromSeconds(0.1), "CQ N8WCR EN81");
        await r.RunUntilAsync(MyFirstSlot.AddSeconds(0.9)); // 0.6 s after the Tx start

        r.Session.CallStation("N8WCR").Should().BeTrue();
        await r.RunUntilAsync(MySecondSlot.AddSeconds(1));

        r.Radio.PttLog.Should().NotContain(p => p.TimeUtc < MySecondSlot, "nothing is keyed in a slot too far along");
        var (message, started) = r.Sent.Should().ContainSingle().Subject;
        message.Should().Be("N8WCR W7LIT DN40");
        started.Should().BeCloseTo(MySecondSlot + TxStart, TimeSpan.FromMilliseconds(2));
    }

    [Fact]
    public async Task Reply_ReportDecodedOnTime_RReportWholeAtTheTxStart()
    {
        var r = new Rig();
        await r.CallN8wcrAsync();
        r.Decoder.Script(ReportSlot, TimeSpan.FromSeconds(0.2), "W7LIT N8WCR -16");

        await r.RunUntilAsync(MySecondSlot + SlotLength);

        var (message, started) = r.Sent.Last();
        message.Should().Be("N8WCR W7LIT R-09");
        started.Should().BeCloseTo(MySecondSlot + TxStart, TimeSpan.FromMilliseconds(2));
        r.PlayedSeconds(1).Should().BeApproximately(Message, 0.001);
    }

    [Fact]
    public async Task Reply_ReportDecodedLateInMySlot_RReportInThisSlotWithAtMostTheMeasuredPartLeftOut()
    {
        var r = new Rig();
        await r.CallN8wcrAsync();
        // The decode of N8WCR's report lands 0.75 s into my slot (0.45 s after the Tx start).
        var landsAt = MySecondSlot.AddSeconds(0.75);
        r.Decoder.Script(ReportSlot, landsAt - ReportSlot - Ft2Timing.CaptureCutoff, "W7LIT N8WCR -16");

        await r.RunUntilAsync(MySecondSlot + SlotLength);

        var (message, started) = r.Sent.Last();
        message.Should().Be("N8WCR W7LIT R-09", "the report was decoded within FT2's late-start limit, so no cycle is lost");
        started.Should().BeOnOrAfter(landsAt).And.BeOnOrBefore(MySecondSlot.AddSeconds(1.1));
        var played = r.Output.Played.Last().Samples.Length / (double)r.Output.SampleRate;
        (Message - played).Should().BeLessThanOrEqualTo(Ft2Timing.MaxMissing.TotalSeconds + 0.001);
        r.Radio.PttLog.Last().TimeUtc.Should().BeBefore(MySecondSlot + SlotLength, "it still ends inside my slot");
        r.Radio.PttLog.Count(p => p.On).Should().Be(r.Radio.PttLog.Count(p => !p.On));
    }

    [Fact]
    public async Task Reply_ReportDecodedTooLate_GridRepeatedThenRReportInMyNextSlot()
    {
        var r = new Rig();
        await r.CallN8wcrAsync();
        // Lands 1.2 s into my slot: past the 0.55 s limit after the Tx start.
        r.Decoder.Script(ReportSlot, MySecondSlot.AddSeconds(1.2) - ReportSlot - Ft2Timing.CaptureCutoff, "W7LIT N8WCR -16");

        await r.RunUntilAsync(MyThirdSlot + SlotLength);

        var second = r.Sent.Where(s => s.StartedUtc >= MySecondSlot && s.StartedUtc < MySecondSlot + SlotLength).ToList();
        second.Should().ContainSingle("the hold ran out and my last message was repeated")
            .Which.Message.Should().Be("N8WCR W7LIT DN40", "the report came too late to start it partway");
        // Held up to 0.55 s after the Tx start for the decode, then sent keeping its place: at most 0.75 s left out.
        var repeat = r.Output.Played.Single(p => p.StartedUtc >= MySecondSlot && p.StartedUtc < MySecondSlot + SlotLength);
        (Message - repeat.Samples.Length / (double)r.Output.SampleRate).Should().BeInRange(0.0, Ft2Timing.MaxMissing.TotalSeconds + 0.001);
        r.Sent.Should().Contain(s => s.Message == "N8WCR W7LIT R-09" && s.StartedUtc >= MyThirdSlot && s.StartedUtc < MyThirdSlot + SlotLength);
        r.Radio.PttLog.Last().On.Should().BeFalse();
    }

    [Fact]
    public async Task Call_ClockOffBy0_7s_RefusedInFt2()
    {
        var r = new Rig();
        r.Session.SetClockOffset(0.7); // fine for FT8 (2 s limit), too far for FT2's 0.5 s
        r.Decoder.Script(CqSlot, TimeSpan.FromSeconds(0.1), "CQ N8WCR EN81");
        await r.RunUntilAsync(CqSlot.AddSeconds(3.5));

        r.Session.CallStation("N8WCR");
        await r.RunUntilAsync(MySecondSlot + SlotLength);

        r.Sent.Should().BeEmpty();
        r.Radio.PttLog.Should().BeEmpty("the radio is never keyed with the clock off");
        r.Session.Snapshot.Fault.Should().Contain("0.5 s");
    }

    [Fact]
    public async Task Call_ClockOffBy0_4s_SentInFt2()
    {
        var r = new Rig();
        r.Session.SetClockOffset(-0.4);
        await r.CallN8wcrAsync();
    }
}
