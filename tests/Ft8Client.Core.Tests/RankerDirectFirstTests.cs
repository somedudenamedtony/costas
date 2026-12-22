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

public class RankerDirectFirstTests
{
    private static readonly DateTime T0 = new(2026, 1, 4, 2, 50, 0, DateTimeKind.Utc);

    private static ReceptionReport Report(string receiver, int snr) =>
        new(receiver, null, TestData.Countries.Lookup(receiver)?.Entity.Key, null, "20m", "FT8", snr, T0.AddMinutes(-2));

    // Two new countries at the same signal. Japan only hears me through another Japanese station, strongly; ZL2RPA
    // hears me itself, weakly. A third new country has no reports at all.
    private static RankResult Rank(bool preferHearsMe = true, params ReceptionReport[] reports)
    {
        var t = new StationTracker("W7LIT", "DN40", TestData.Countries, Mode.Ft8);
        t.ApplySlot(T0, [HeardMessage.From(new Decode(T0, -10, 0.1, 1200, "CQ JA1ABC PM95", false)),
                         HeardMessage.From(new Decode(T0, -10, 0.1, 1500, "CQ ZL2RPA RF70", false)),
                         HeardMessage.From(new Decode(T0, -10, 0.1, 1800, "CQ VK3XYZ QF22", false))]);
        var hears = new HearsMe("20m");
        foreach (var r in reports) hears.Add(r);
        return Ranker.Rank(new RankInput(t.Stations, LogIndex.Build([]), hears, new RankingSettings { PreferHearsMe = preferHearsMe },
            TestData.Countries.Lookup("W7LIT"), "20m", "FT8", T0 + TimeSpan.FromSeconds(16), TestData.Countries));
    }

    private static readonly ReceptionReport[] DirectWeakRegionalStrong = [Report("JH1QRS", 5), Report("ZL2RPA", -20)];

    [Fact]
    public void Rank_DirectWeakAgainstRegionalStrong_DirectFirst()
    {
        var r = Rank(reports: DirectWeakRegionalStrong);

        r.Line.Select(x => (x.Station.Call, x.Hears.Kind)).Should().StartWith(new[]
        {
            ("ZL2RPA", HearsYouKind.Direct), ("JA1ABC", HearsYouKind.Regional),
        });
    }

    [Fact]
    public void Rank_DirectWeakAgainstNoReports_DirectFirst()
    {
        var r = Rank(reports: [Report("ZL2RPA", -24)]);

        r.Line[0].Station.Call.Should().Be("ZL2RPA");
    }

    [Fact]
    public void Rank_HearsMeNotPreferred_OrderIgnoresReports()
    {
        // Same signal, no preference: call order decides, as before.
        Rank(preferHearsMe: false, reports: DirectWeakRegionalStrong).Line.Select(x => x.Station.Call)
            .Should().Equal("JA1ABC", "VK3XYZ", "ZL2RPA");
    }

    [Fact]
    public void Rank_DirectButLowerNeed_NeedStillFirst()
    {
        var t = new StationTracker("W7LIT", "DN40", TestData.Countries, Mode.Ft8);
        t.ApplySlot(T0, [HeardMessage.From(new Decode(T0, -10, 0.1, 1200, "CQ JA1ABC PM95", false)),
                         HeardMessage.From(new Decode(T0, -10, 0.1, 1500, "CQ ZL2RPA RF70", false))]);
        // ZL2RPA's country is already worked on this band, so JA1ABC is the bigger need even with only a regional report.
        var log = LogIndex.Build([new LogContact("ZL1AAA", "20m", "FT8", "RF72", TestData.Countries.Lookup("ZL1AAA")!.Entity.Key, null, false, T0.AddDays(-30))]);
        var hears = new HearsMe("20m");
        foreach (var rep in DirectWeakRegionalStrong) hears.Add(rep);

        var r = Ranker.Rank(new RankInput(t.Stations, log, hears, new RankingSettings(), TestData.Countries.Lookup("W7LIT"), "20m",
            "FT8", T0 + TimeSpan.FromSeconds(16), TestData.Countries));

        r.Line.Select(x => x.Station.Call).Should().Equal("JA1ABC", "ZL2RPA");
    }

    [Fact]
    public void AutoCallNext_DirectWeakAgainstRegionalStrong_CallsTheDirectStation()
    {
        var line = Rank(reports: DirectWeakRegionalStrong).Line;

        AutoCall.Next(line, new HashSet<string>(StringComparer.Ordinal))!.Station.Call.Should().Be("ZL2RPA");
    }
}
