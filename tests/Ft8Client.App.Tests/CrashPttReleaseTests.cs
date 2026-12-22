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
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Time;
using Ft8Client.Core.Transmit;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>
/// The crash row of the transmit fault matrix: an unhandled exception on any thread goes through Program.LastChance,
/// which must unkey a radio that is on the air before the process ends.
/// </summary>
public class CrashPttReleaseTests
{
    [Fact]
    public void LastChance_CrashWhileKeyed_ReleasesPtt()
    {
        var clock = new ManualClock(new DateTime(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc));
        var radio = new SimulatedRig(clock);
        var tx = new Transmitter(radio, new NullAudioOutput { Now = () => clock.UtcNow }, clock, ReferenceData.LoadFrequencies());
        var slots = new SlotClock(clock, Mode.Ft8);
        slots.Event += tx.OnSlotEvent;
        tx.Prepare(new TxPlan(new DateTime(2026, 1, 4, 2, 54, 15, DateTimeKind.Utc), "CQ W7LIT DN40", null, null), Mode.Ft8, 1500,
            new TxGuardInput("20m", 14_074_000, 0.0, 2.0, null, true), out var why).Should().NotBeNull(why);
        var deadline = clock.UtcNow.AddSeconds(30);
        while (!radio.Ptt)
        {
            clock.UtcNow.Should().BeBefore(deadline, "the transmission keys the radio in its slot");
            clock.Advance(TimeSpan.FromMilliseconds(5));
            slots.Poll();
            tx.Poll();
        }

        var before = Program.CrashTransmitter;
        try
        {
            Program.CrashTransmitter = () => tx;
            Program.LastChance(new InvalidOperationException("a test crash on a background thread"));
        }
        finally
        {
            Program.CrashTransmitter = before;
        }

        radio.Ptt.Should().BeFalse("the crash path releases PTT before the process ends");
        radio.PttLog.Last().On.Should().BeFalse();
    }
}
