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

/// <summary>Followed stations (issue #259) are listed apart, in the order followed, and in no other list.</summary>
public class RankerFollowTests
{
    private static readonly DateTime T0 = new(2026, 1, 4, 2, 50, 0, DateTimeKind.Utc); // even slot
    private static readonly TimeSpan Slot = TimeSpan.FromSeconds(15);

    private static DateTime S(int n) => T0 + n * Slot;

    private static HeardMessage H(DateTime slot, string text, int snr = -10, int offset = 1200) =>
        HeardMessage.From(new Decode(slot, snr, 0.1, offset, text, false));

    private static StationTracker Heard(params string[] lines)
    {
        var t = new StationTracker("W7LIT", "DN40", TestData.Countries, Mode.Ft8);
        t.ApplySlot(S(0), lines.Select((l, i) => H(S(0), l, offset: 600 + 200 * i)).ToList());
        return t;
    }

    private static RankResult Rank(StationTracker t, IReadOnlyList<string>? followed, LogIndex? log = null) => Ranker.Rank(new RankInput(
        t.Stations, log ?? LogIndex.Build([]), null, new RankingSettings(), TestData.Countries.Lookup("W7LIT"), "20m", "FT8", S(1),
        TestData.Countries, Followed: followed));

    private static IEnumerable<string> Calls(IEnumerable<RankedStation> list) => list.Select(x => x.Station.Call);

    [Fact]
    public void Rank_NothingFollowed_FollowingEmptyAndListsAsBefore()
    {
        var t = Heard("CQ ZL2RPA RF70", "K1ABC EA8XX -10");
        var before = Rank(t, null);
        var none = Rank(t, []);

        before.Following.Should().BeEmpty();
        none.Following.Should().BeEmpty();
        Calls(none.Line).Should().Equal(Calls(before.Line)).And.Contain("ZL2RPA");
        Calls(none.Watching).Should().Equal(Calls(before.Watching)).And.Contain("EA8XX");
    }

    [Fact]
    public void Rank_FollowedCqCaller_InFollowingNotInLine()
    {
        var r = Rank(Heard("CQ ZL2RPA RF70", "CQ JA1XYZ PM95"), ["ZL2RPA"]);

        r.Following.Should().ContainSingle().Which.Callable.Should().BeTrue();
        Calls(r.Line).Should().Equal("JA1XYZ");
    }

    [Fact]
    public void Rank_FollowedBusyStation_InFollowingWithReasonNotInWatching()
    {
        var r = Rank(Heard("K1ABC EA8XX -10"), ["EA8XX"]);

        var f = r.Following.Should().ContainSingle().Subject;
        f.Callable.Should().BeFalse();
        f.Reason!.Kind.Should().Be(WatchReasonKind.InContact);
        f.Reason.OtherCall.Should().Be("K1ABC");
        r.Watching.Should().NotContain(x => x.Station.Call == "EA8XX");
    }

    [Fact]
    public void Rank_FollowedWorkedStation_InFollowingNotInRepeats()
    {
        var zl = TestData.Countries.Lookup("ZL2RPA")!.Entity.Key;
        var log = LogIndex.Build([new LogContact("ZL2RPA", "20m", "FT8", "RF70", zl, null, false, T0.AddDays(-3))]);
        var r = Rank(Heard("CQ ZL2RPA RF70"), ["ZL2RPA"], log);

        r.Following.Should().ContainSingle().Which.Need.Tag.Should().Be(NeedTag.Worked);
        r.Worked.Should().BeEmpty();
    }

    [Fact]
    public void Rank_SeveralFollowed_InTheOrderFollowedNotTheirRank()
    {
        var t = Heard("CQ ZL2RPA RF70", "K1ABC EA8XX -10", "CQ JA1XYZ PM95");
        var r = Rank(t, ["JA1XYZ", "EA8XX", "ZL2RPA"]);

        Calls(r.Following).Should().Equal("JA1XYZ", "EA8XX", "ZL2RPA");
        r.Line.Should().BeEmpty();
        r.Watching.Should().BeEmpty();
    }

    [Fact]
    public void Rank_FollowedInLowerCaseOrTwice_MatchedOnce()
    {
        var r = Rank(Heard("CQ ZL2RPA RF70"), ["zl2rpa", "ZL2RPA"]);

        Calls(r.Following).Should().Equal("ZL2RPA");
    }

    [Fact]
    public void Rank_FollowedCallNotHeard_NotListed()
    {
        var r = Rank(Heard("CQ ZL2RPA RF70"), ["VK9XX"]);

        r.Following.Should().BeEmpty();
        Calls(r.Line).Should().Equal("ZL2RPA");
    }

    [Fact]
    public void Rank_FollowedStationCallingMe_AlsoInCallingMe()
    {
        var r = Rank(Heard("W7LIT ZL2RPA RF70"), ["ZL2RPA"]);

        Calls(r.Following).Should().Equal("ZL2RPA");
        r.Following[0].CallingMe.Should().BeTrue();
        Calls(r.CallingMe).Should().Equal("ZL2RPA");
        r.Line.Should().BeEmpty();
    }
}
