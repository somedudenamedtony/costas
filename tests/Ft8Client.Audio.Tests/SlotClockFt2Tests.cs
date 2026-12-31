// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Audio.Timing;
using Ft8Client.Core;
using Ft8Client.Core.Ft2;
using Ft8Client.Core.Time;

namespace Ft8Client.Audio.Tests;

public class SlotClockFt2Tests
{
    private static DateTime T(int h, int m, double s) => new DateTime(2026, 1, 4, h, m, 0, DateTimeKind.Utc).AddSeconds(s);

    private static void Run(SlotClock c, ManualClock t, TimeSpan duration, int stepMs = 5)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += TimeSpan.FromMilliseconds(stepMs))
        {
            t.Advance(TimeSpan.FromMilliseconds(stepMs));
            c.Poll();
        }
    }

    [Fact]
    public void Poll_Ft2_SixteenSlotsAMinuteWithEveryMarkInOrder()
    {
        var time = new ManualClock(T(2, 53, 59.9));
        var c = new SlotClock(time, Mode.Ft2);
        var ev = new List<SlotEvent>();
        c.Event += ev.Add;
        c.Poll();

        Run(c, time, TimeSpan.FromSeconds(60));

        var starts = ev.Where(e => e.Mark == SlotMark.Start).Select(e => e.SlotStartUtc).ToList();
        starts.Should().HaveCount(16);
        starts[0].Should().Be(T(2, 54, 0));
        starts[1].Should().Be(T(2, 54, 3.75));
        starts.Should().OnlyContain(s => s.Kind == DateTimeKind.Utc);
        ev.Take(5).Select(e => e.Mark).Should().Equal(SlotMark.Start, SlotMark.PttOn, SlotMark.TxStart, SlotMark.EarlyDecode, SlotMark.CaptureCutoff);
        ev.Should().OnlyContain(e => e.Mode == Mode.Ft2);
        ev.Should().OnlyContain(e => e.LateBy < TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public void OffsetOf_Ft2_TxAt300MsPttLeadBeforeItCutoffAfterTheRecording()
    {
        var c = new SlotClock(new ManualClock(T(2, 54, 0)), Mode.Ft2);

        c.OffsetOf(SlotMark.TxStart, Mode.Ft2).Should().Be(TimeSpan.FromMilliseconds(300));
        c.OffsetOf(SlotMark.PttOn, Mode.Ft2).Should().Be(TimeSpan.FromMilliseconds(100), "the default 200 ms PTT lead");
        c.OffsetOf(SlotMark.CaptureCutoff, Mode.Ft2).Should().Be(Ft2Timing.CaptureCutoff);
        c.OffsetOf(SlotMark.EarlyDecode, Mode.Ft2).Should().Be(c.OffsetOf(SlotMark.CaptureCutoff, Mode.Ft2), "FT2 has no early pass");
        c.OffsetOf(SlotMark.CaptureCutoff, Mode.Ft2).Should().BeLessThan(ModeInfo.SlotLength(Mode.Ft2));
    }

    [Fact]
    public void OffsetOf_Ft2PttLeadLongerThanTxStart_KeysAtTheSlotStartNotBeforeIt()
    {
        var c = new SlotClock(new ManualClock(T(2, 54, 0)), Mode.Ft2, pttLeadMs: 450);

        c.OffsetOf(SlotMark.PttOn, Mode.Ft2).Should().Be(TimeSpan.Zero);
        c.OffsetOf(SlotMark.PttOn, Mode.Ft8).Should().Be(TimeSpan.FromMilliseconds(50), "FT8 still has room for it");
    }

    [Fact]
    public void SetMode_Ft8ToFt2_TakesEffectAtNextBoundary()
    {
        var time = new ManualClock(T(2, 53, 14.9));
        var c = new SlotClock(time, Mode.Ft8);
        var ev = new List<SlotEvent>();
        c.Event += ev.Add;
        c.Poll();
        Run(c, time, TimeSpan.FromSeconds(1));

        c.SetMode(Mode.Ft2);
        Run(c, time, TimeSpan.FromSeconds(20));

        var starts = ev.Where(e => e.Mark == SlotMark.Start).Select(e => (e.SlotStartUtc, e.Mode)).ToList();
        starts[0].Should().Be((T(2, 53, 15), Mode.Ft8));
        starts[1].Should().Be((T(2, 53, 30), Mode.Ft2));
        starts[2].Should().Be((T(2, 53, 33.75), Mode.Ft2));
    }

    [Fact]
    public void SetMode_KeyboardModeAfterFt2_KeepsFt2Timing()
    {
        var time = new ManualClock(T(2, 53, 59.9));
        var c = new SlotClock(time, Mode.Ft2);
        var ev = new List<SlotEvent>();
        c.Event += ev.Add;
        c.Poll();

        c.SetMode(Mode.Psk31);
        Run(c, time, TimeSpan.FromSeconds(8));

        ev.Where(e => e.Mark == SlotMark.Start).Should().OnlyContain(e => e.Mode == Mode.Ft2);
    }

    [Fact]
    public void Recorder_Ft2Slot_RecordsLeadPlusOneDecode()
    {
        var r = new SlotRecorder();
        r.BeginSlot(T(2, 54, 0), Mode.Ft2);
        r.Append(Enumerable.Repeat(0.5f, 50_000).ToArray()); // more than one FT2 slot's worth

        var a = r.Cutoff()!;

        a.Mode.Should().Be(Mode.Ft2);
        a.Samples12k.Length.Should().Be(Ft2Timing.RecordSamples);
        a.Samples12k.Should().OnlyContain(v => v == 16384);
    }
}
