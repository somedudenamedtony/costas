// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Decoding;
using Ft8Client.Core.Keyboard;
using Ft8Client.Core.Stations;

namespace Ft8Client.Core.Tests;

/// <summary>Stations kept listed while silent because the operator follows them (issue #259).</summary>
public class StationTrackerKeptTests
{
    private static readonly DateTime T0 = new(2026, 1, 4, 2, 50, 0, DateTimeKind.Utc); // even slot
    private static readonly TimeSpan Slot = TimeSpan.FromSeconds(15);

    private static DateTime S(int n) => T0 + n * Slot;

    private static HeardMessage H(DateTime slot, string text) => HeardMessage.From(new Decode(slot, -10, 0.1, 1200, text, false));

    private static StationTracker NewTracker() => new("W7LIT", "DN40", TestData.Countries, Mode.Ft8);

    // Applies empty slots of ZL2RPA's parity from slot `from` to `to`, two at a time.
    private static void Silence(StationTracker t, int from, int to)
    {
        for (var i = from; i <= to; i += 2) t.ApplySlot(S(i), []);
    }

    [Fact]
    public void ApplySlot_NotKeptSilentFiveMinutes_Removed()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70")]);
        Silence(t, 2, 20); // slot 20 starts 5 minutes after it was heard

        t.Find("ZL2RPA").Should().BeNull();
    }

    [Fact]
    public void ApplySlot_KeptSilentTenMinutes_StillListedAsQuiet()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70"), H(S(0), "CQ JA1XYZ PM95")]);
        t.SetKept(["zl2rpa"]);
        Silence(t, 2, 40);

        var s = t.Find("ZL2RPA");
        s.Should().NotBeNull();
        s!.State.Should().Be(StationState.Quiet);
        s.LastHeardUtc.Should().Be(S(0));
        t.Find("JA1XYZ").Should().BeNull("only the kept station stays");
    }

    [Fact]
    public void ApplySlot_KeptThenNoLongerKept_RemovedAtTheNextSlot()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70")]);
        t.SetKept(["ZL2RPA"]);
        Silence(t, 2, 30);
        t.Find("ZL2RPA").Should().NotBeNull();

        t.SetKept([]);
        t.Find("ZL2RPA").Should().NotBeNull("nothing is removed until the next slot");
        t.ApplySlot(S(32), []);
        t.Find("ZL2RPA").Should().BeNull();
    }

    [Fact]
    public void ApplySlot_KeptStationHeardAgain_UpdatesAsUsual()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70")]);
        t.SetKept(["ZL2RPA"]);
        Silence(t, 2, 30);
        t.ApplySlot(S(32), [H(S(32), "K1ABC ZL2RPA -10")]);

        var s = t.Find("ZL2RPA")!;
        s.State.Should().Be(StationState.InContact);
        s.Partner.Should().Be("K1ABC");
        s.LastHeardUtc.Should().Be(S(32));
        t.KeptPastRemoval("ZL2RPA").Should().BeFalse();
    }

    [Fact]
    public void KeptPastRemoval_KeptAndSilentPastTheUsualTime_True()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70")]);
        t.SetKept(["ZL2RPA"]);
        Silence(t, 2, 18);
        t.KeptPastRemoval("ZL2RPA").Should().BeFalse("4.5 minutes is within the usual 5");

        t.ApplySlot(S(20), []);
        t.KeptPastRemoval("zl2rpa").Should().BeTrue();
    }

    [Fact]
    public void KeptPastRemoval_NotKeptOrUnknownOrNoSlotYet_False()
    {
        var t = NewTracker();
        t.KeptPastRemoval("ZL2RPA").Should().BeFalse();
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70"), H(S(0), "CQ JA1XYZ PM95")]);
        t.SetKept(["ZL2RPA"]);
        Silence(t, 2, 4);

        t.KeptPastRemoval("JA1XYZ").Should().BeFalse();
        t.KeptPastRemoval("VK9XX").Should().BeFalse();
    }

    [Fact]
    public void ApplySlot_KeptWithLongerKeepCqCallers_UsesThatTimeForPastRemoval()
    {
        var t = NewTracker();
        t.KeepFor = TimeSpan.FromMinutes(10);
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70")]);
        t.SetKept(["ZL2RPA"]);
        Silence(t, 2, 22);

        t.KeptPastRemoval("ZL2RPA").Should().BeFalse("the operator keeps CQ callers 10 minutes");
    }

    [Fact]
    public void SetKept_Null_Throws()
    {
        var act = () => NewTracker().SetKept(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Clear_Kept_ForgetsTheKeptList()
    {
        var t = NewTracker();
        t.SetKept(["ZL2RPA"]);
        t.Clear();
        t.ApplySlot(S(0), [H(S(0), "CQ ZL2RPA RF70")]);
        Silence(t, 2, 20);

        t.Find("ZL2RPA").Should().BeNull();
    }

    [Fact]
    public void AgeText_KeptKeyboardStationSilentTenMinutes_StillListed()
    {
        var t = new StationTracker("W7LIT", "DN40", TestData.Countries, Mode.Psk31);
        var t0 = new DateTime(2026, 10, 13, 18, 0, 0, DateTimeKind.Utc);
        t.ApplyText(new TextHeard("KP4JRS", null, true, true, "cq cq", t0, 1180, -5));
        t.ApplyText(new TextHeard("EA8TL", null, true, true, "cq cq", t0, 1500, -5));
        t.SetKept(["KP4JRS"]);
        t.AgeText(t0.AddMinutes(4));
        t.KeptPastRemoval("KP4JRS").Should().BeFalse();

        t.AgeText(t0.AddMinutes(10));
        t.Find("KP4JRS").Should().NotBeNull();
        t.Find("EA8TL").Should().BeNull();
        t.KeptPastRemoval("KP4JRS").Should().BeTrue();
    }
}
