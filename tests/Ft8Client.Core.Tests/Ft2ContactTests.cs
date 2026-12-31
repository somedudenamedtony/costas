// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Contacts;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Stations;
using Ft8Client.Core.Time;

namespace Ft8Client.Core.Tests;

/// <summary>
/// FT2 runs the same contact engine and station list as FT8 and FT4, in 3.75 s slots, without Fox/Hound (WS has no
/// Hound mode in FT2, so a multi-answer message in FT2 is not a Fox).
/// </summary>
public class Ft2ContactTests
{
    private static readonly DateTime T0 = new(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc); // an even FT2 slot

    private static DateTime S(int n) => T0 + n * ModeInfo.SlotLength(Mode.Ft2);

    private static HeardMessage H(DateTime slot, string text, int offset = 1400, int snr = -10) =>
        HeardMessage.From(new Decode(slot, snr, -0.2, offset, text, false));

    [Fact]
    public void Parity_Ft2Slots_AlternateEvery3750Ms()
    {
        SlotMath.Parity(S(0), Mode.Ft2).Should().Be(SlotParity.Even);
        SlotMath.Parity(S(1), Mode.Ft2).Should().Be(SlotParity.Odd);
        SlotMath.SlotStart(S(1).AddSeconds(3.7), Mode.Ft2).Should().Be(S(1));
        SlotMath.SlotStart(S(1).AddSeconds(3.75), Mode.Ft2).Should().Be(S(2));
        SlotMath.NextSlotOfParity(S(0), SlotParity.Even, Mode.Ft2).Should().Be(S(2));
    }

    [Fact]
    public void Parity_Ft2AcrossMidnight_StillAlternates()
    {
        var last = new DateTime(2026, 1, 4, 23, 59, 56, 250, DateTimeKind.Utc);
        SlotMath.SlotStart(last, Mode.Ft2).Should().Be(last);
        SlotMath.Parity(last, Mode.Ft2).Should().Be(SlotParity.Odd);
        SlotMath.Parity(last.AddSeconds(3.75), Mode.Ft2).Should().Be(SlotParity.Even);
    }

    [Fact]
    public void ApplySlot_Ft2MultiAnswerMessage_NotAFox()
    {
        var t = new StationTracker("W7LIT", "DN40", TestData.Countries, Mode.Ft2);
        t.ApplySlot(S(0), [H(S(0), "K1ABC RR73; W9XYZ <KH1X> -11"), H(S(0), "K2ABC KH1X -11", 480), H(S(0), "K3ABC KH1X -08", 540)]);

        t.Find("KH1X")!.RunsFox.Should().BeFalse("FT2 has no Fox/Hound mode, so a Hound reply would never be heard");
    }

    [Fact]
    public void ApplySlot_SameMessagesInFt8_IsAFox()
    {
        // The same decodes in FT8 mark the Fox, so the FT2 test above checks the mode and not the messages.
        var t = new StationTracker("W7LIT", "DN40", TestData.Countries, Mode.Ft8);
        var s0 = new DateTime(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc);
        t.ApplySlot(s0, [H(s0, "K1ABC RR73; W9XYZ <KH1X> -11")]);

        t.Find("KH1X")!.RunsFox.Should().BeTrue();
    }

    [Fact]
    public void OnDecodes_Ft2CalledStationSendsMultiAnswer_StaysAnOrdinaryContact()
    {
        var e = new ContactEngine("W7LIT", "DN40", new ContactSettings(), T0) { IsFox = _ => true };
        string? hound = null;
        e.HoundStarted += c => hound = c;
        e.CallStation("KH1X", "AJ10", -15, SlotParity.Even, 1400, T0, fox: false);

        e.OnDecodes(S(0), Mode.Ft2, [H(S(0), "CQ KH1X AJ10")], S(0).AddSeconds(3.5));
        var call = e.PlanTransmission(S(1), Mode.Ft2, S(1).AddSeconds(-0.3));
        call!.Message.Should().Be("KH1X W7LIT DN40");
        e.OnTransmitted(call, S(1).AddSeconds(0.3));
        e.OnDecodes(S(2), Mode.Ft2, [H(S(2), "K1ABC RR73; W9XYZ <KH1X> -11")], S(2).AddSeconds(3.5));

        hound.Should().BeNull();
        e.InHoundContact.Should().BeFalse();
        e.View!.Flow.Should().Be(ContactFlow.AnswerCq);
    }

    [Fact]
    public void Contact_Ft2AnswerCq_RunsToTheLogIn3750MsSlots()
    {
        var e = new ContactEngine("W7LIT", "DN40", new ContactSettings(), T0);
        var logs = new List<ContactLogEntry>();
        e.Logged += logs.Add;
        e.CallStation("K1ABC", "FN42", -8, SlotParity.Even, 1400, T0);

        TxPlan Send(int slot)
        {
            var plan = e.PlanTransmission(S(slot), Mode.Ft2, S(slot).AddSeconds(-0.3));
            plan.Should().NotBeNull($"slot {slot} is mine");
            e.OnTransmitted(plan!, S(slot).AddSeconds(0.3));
            return plan!;
        }

        void Hear(int slot, string text) => e.OnDecodes(S(slot), Mode.Ft2, [H(S(slot), text, snr: -8)], S(slot).AddSeconds(3.5));

        Send(1).Message.Should().Be("K1ABC W7LIT DN40");
        Hear(2, "W7LIT K1ABC -12");
        Send(3).Message.Should().Be("K1ABC W7LIT R-08");
        Hear(4, "W7LIT K1ABC RR73");
        Send(5).Message.Should().Be("K1ABC W7LIT 73");

        var log = logs.Should().ContainSingle().Which;
        log.Call.Should().Be("K1ABC");
        log.ReportSent.Should().Be(-8);
        log.ReportReceived.Should().Be(-12);
        (log.TimeOffUtc - log.TimeOnUtc).Should().BeLessThan(TimeSpan.FromSeconds(30), "five FT2 slots");
    }
}
