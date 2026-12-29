// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Decoding;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;

namespace Ft8Client.Core.Tests;

/// <summary>A station calling me leads Next in line and the Repeats ranking (owner request 2026-12-29).</summary>
public class RankerCallingMeFirstTests
{
    private static readonly DateTime T0 = new(2026, 12, 29, 20, 0, 0, DateTimeKind.Utc); // even slot
    private static readonly TimeSpan Slot = TimeSpan.FromSeconds(15);

    private static DateTime S(int n) => T0 + n * Slot;

    private static HeardMessage H(DateTime slot, string text, int snr = -10, int offset = 1200) =>
        HeardMessage.From(new Decode(slot, snr, 0.1, offset, text, false));

    private static StationTracker NewTracker() => new("W7LIT", "DN40", TestData.Countries, Mode.Ft8);

    // The US (FN42) is in the log on 20 m FT8, so a US station in FN42 is a New call (tier 4); W1AW and N1AX are worked.
    private static LogIndex Log()
    {
        var us = TestData.Countries.Lookup("W1AW")!.Entity.Key;
        return LogIndex.Build(
        [
            new LogContact("W1AW", "20m", "FT8", "FN42", us, null, false, T0.AddDays(-30)),
            new LogContact("N1AX", "20m", "FT8", "FN42", us, null, false, T0.AddDays(-30)),
        ]);
    }

    private static RankResult Rank(StationTracker t, DateTime now) => Ranker.Rank(new RankInput(
        t.Stations, Log(), null, new RankingSettings { PreferNewParks = false },
        TestData.Countries.Lookup("W7LIT"), "20m", "FT8", now, TestData.Countries));

    [Fact]
    public void Rank_CallerAndNewCountryInSameSlot_CallerFirst()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ JA1ABC PM95", snr: 5, offset: 900), H(S(0), "W7LIT K1ABC FN42", snr: -18, offset: 1500)]);

        var r = Rank(t, S(1));

        r.Line.Select(x => x.Station.Call).Should().Equal("K1ABC", "JA1ABC");
        r.Line[0].Need.Tag.Should().Be(NeedTag.NewCall);
    }

    [Fact]
    public void Rank_CqHeardInALaterSlotThanTheCaller_CallerStillFirst()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "W7LIT K1ABC FN42")]);
        t.ApplySlot(S(1), [H(S(1), "CQ JA1ABC PM95")]);

        var r = Rank(t, S(2));

        r.Line.Select(x => x.Station.Call).Should().Equal("K1ABC", "JA1ABC");
    }

    [Fact]
    public void Rank_TwoCallers_UsualOrderBetweenThem()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ K3GHI FN42", offset: 600), H(S(0), "W7LIT K1ABC FN42", offset: 900),
                           H(S(0), "W7LIT JA1ABC PM95", offset: 1500)]);

        var r = Rank(t, S(1));

        r.Line.Select(x => x.Station.Call).Should().Equal("JA1ABC", "K1ABC", "K3GHI");
        r.CallingMe.Select(x => x.Station.Call).Should().BeEquivalentTo("JA1ABC", "K1ABC");
    }

    [Fact]
    public void Rank_CallerStoppedCalling_LosesItsPlaceAtTheTop()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "W7LIT K1ABC FN42")]);
        t.ApplySlot(S(2), [H(S(2), "CQ K1ABC FN42"), H(S(2), "CQ JA1ABC PM95", offset: 1500)]);

        var r = Rank(t, S(3));

        r.Line.Select(x => x.Station.Call).Should().Equal("JA1ABC", "K1ABC");
        r.CallingMe.Should().BeEmpty();
    }

    [Fact]
    public void Rank_WorkedStationCallingMe_LeadsTheWorkedList()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ N1AX FN42", snr: 0, offset: 900), H(S(0), "W7LIT W1AW FN42", snr: -20, offset: 1500)]);

        var r = Rank(t, S(1));

        r.Worked.Select(x => x.Station.Call).Should().Equal("W1AW", "N1AX");
    }

    [Fact]
    public void AutoCallNext_CallerInTheLine_PicksTheCallerFirst()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ JA1ABC PM95", snr: 5, offset: 900), H(S(0), "W7LIT K1ABC FN42", offset: 1500)]);

        var r = Rank(t, S(1));

        AutoCall.Next(r.Line, new HashSet<string>(StringComparer.Ordinal))!.Station.Call.Should().Be("K1ABC");
    }

    [Fact]
    public void CallingMeNow_CallerMissedItsLastSlot_False()
    {
        var caller = new Station { Call = "K1ABC", State = StationState.CallingMe, MissedSlots = 1 };
        var ranked = new RankedStation(caller, new NeedResult(NeedTag.NewCall, 4), new HearsYou(HearsYouKind.None), Chance.Fair, false, null);

        ranked.CallingMe.Should().BeTrue();
        ranked.CallingMeNow.Should().BeFalse();
    }
}
