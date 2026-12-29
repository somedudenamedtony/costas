// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Awards;
using Ft8Client.Core.Logbook;

namespace Ft8Client.Core.Tests;

public class QrzAwardBuilderTests
{
    private static readonly DateTime D = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static QrzAwardSummary Build(params LogContact[] contacts) => QrzAwardBuilder.Build(contacts, TestData.Countries, D);

    private static QrzAwardSummary BuildAt(DateTime now, params LogContact[] contacts) => QrzAwardBuilder.Build(contacts, TestData.Countries, now);

    // A contact; "qrz" and "lotw" say which confirmations it has, "any" is the combined confirmed flag (eQSL, card...).
    private static LogContact C(string call, string? entity, string band = "20m", bool qrz = false, bool lotw = false, bool any = false,
                                string? region = null, string? grid = null, string? county = null, DateTime? on = null) =>
        new(call, band, "FT8", grid, entity, region, any || qrz || lotw, on ?? D, lotw, qrz, county);

    [Fact]
    public void Build_EmptyLog_NothingWorkedAndEveryGoalSet()
    {
        var s = Build();

        s.DxWorld.Worked.Should().Be(0);
        s.DxWorld.Goal.Should().Be(100);
        s.GridSquared.Goal.Should().Be(100);
        s.UnitedStates.Missing.Should().HaveCount(50);
        s.Continents.Missing.Select(i => i.Key).Should().Equal("AF", "AS", "EU", "NA", "SA", "OC");
        (s.Counties.Worked, s.Counties.Confirmed, s.Counties.Goal, s.Counties.UsContactsWithoutCounty).Should().Be((0, 0, 100, 0));
        s.Counties.Unconfirmed.Should().BeEmpty();
        s.MasterOfRadio.Select(r => (r.Continent, r.Goal)).Should().Equal(("AF", 76), ("AS", 54), ("EU", 66), ("NA", 49), ("SA", 30), ("OC", 60));
        s.UnHq.Should().Be(AwardItemStatus.NotWorked);
        s.ItuHq.Should().Be(AwardItemStatus.NotWorked);
        s.ThirtyYears.Goal.Should().Be(30);
        s.Friendship.Goal.Should().Be(25);
        s.TwelveDays.ConfirmedDays.Should().Be(0);
        s.Usa250!.Goal.Should().Be(250);
        s.QrzConfirmations.Should().Be(0);
    }

    [Fact]
    public void Build_EqslOrCardConfirmationOnly_DoesNotCountForQrz()
    {
        var s = Build(C("JA1AAA", "JA", any: true, grid: "PM95"));

        s.DxWorld.Worked.Should().Be(1);
        s.DxWorld.Confirmed.Should().Be(0);
        s.GridSquared.Confirmed.Should().Be(0);
        s.Continents.Confirmed.Should().Be(0);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Build_QrzOrLotwConfirmation_CountsAsConfirmed(bool qrz, bool lotw)
    {
        var s = Build(C("JA1AAA", "JA", qrz: qrz, lotw: lotw, grid: "PM95"));

        s.DxWorld.Confirmed.Should().Be(1);
        s.GridSquared.Confirmed.Should().Be(1);
        s.Continents.Confirmed.Should().Be(1);
    }

    [Fact]
    public void Build_MissingEntityKey_LooksUpTheCall()
    {
        var s = Build(C("JT1AA", null, qrz: true));

        s.DxWorld.Confirmed.Should().Be(1);
        s.Continents.Unconfirmed.Should().BeEmpty();
        s.Continents.Missing.Should().NotContain(i => i.Key == "AS");
    }

    [Fact]
    public void Build_UnknownCallAndNoEntity_CountsOnlyAsAContact()
    {
        var s = Build(C("Q0ZZZ", null, qrz: true, grid: "AA00"));

        s.DxWorld.Worked.Should().Be(0);
        s.GridSquared.Confirmed.Should().Be(1);
        s.ThirtyYears.Worked.Should().Be(1);
    }

    [Fact]
    public void Build_Grids_CountFourCharactersOnAnyBand()
    {
        var s = Build(C("K1ABC", "K", "20m", qrz: true, grid: "FN42ab"), C("K1ABC", "K", "40m", grid: "fn42"), C("K2ABC", "K", "6m", grid: "FN31"),
            C("K3ABC", "K", grid: "junk"));

        s.GridSquared.Worked.Should().Be(2);
        s.GridSquared.Confirmed.Should().Be(1);
    }

    [Fact]
    public void Build_UnitedStates_DistrictOfColumbiaCountsAsMaryland()
    {
        var s = Build(C("W3DC", "K", qrz: true, region: "DC"), C("K3DC", "K", region: "District of Columbia"));

        s.UnitedStates.Confirmed.Should().Be(1);
        s.UnitedStates.Missing.Should().NotContain(i => i.Key == "MD");
    }

    [Fact]
    public void Build_UnitedStates_AlaskaAndHawaiiCountWithNoStateLogged()
    {
        var s = Build(C("KL7AA", "KL", qrz: true), C("KH6AA", "KH6", lotw: true));

        s.UnitedStates.Confirmed.Should().Be(2);
    }

    [Fact]
    public void Build_Counties_CountedFromCntyAndContactsWithoutOneAreReported()
    {
        var s = Build(C("K1ABC", "K", qrz: true, county: "MT,Gallatin"), C("K2ABC", "K", county: "mt, GALLATIN"),
            C("K3ABC", "K", county: "MT,Park"), C("K4ABC", "K"), C("KL7AA", "KL", county: "AK,Juneau"), C("JA1AAA", "JA"));

        s.Counties.Worked.Should().Be(3);
        s.Counties.Confirmed.Should().Be(1);
        s.Counties.UsContactsWithoutCounty.Should().Be(1, "only the US contact with no county; Japan has no counties");
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(99, 100)]
    [InlineData(100, 250)]
    [InlineData(250, 500)]
    [InlineData(2999, 3000)]
    [InlineData(3000, 3000)]
    [InlineData(3100, 3000)]
    public void Build_Counties_GoalIsTheNextEndorsement(int confirmed, int goal)
    {
        var contacts = Enumerable.Range(0, confirmed).Select(i => C("K1ABC", "K", qrz: true, county: "TX,County " + i)).ToArray();

        var s = Build(contacts);

        s.Counties.Goal.Should().Be(goal);
        s.Counties.Reached.Should().Be(confirmed >= 100);
    }

    [Theory]
    [InlineData("MT,Gallatin", "MT,GALLATIN")]
    [InlineData(" mt ,  Lewis   and Clark ", "MT,LEWIS AND CLARK")]
    [InlineData("Gallatin", null)]
    [InlineData(",Gallatin", null)]
    [InlineData("MT,", null)]
    [InlineData("MT,   ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void CountyKey_Values_NormalisedOrRejected(string? cnty, string? expected) =>
        QrzAwardBuilder.CountyKey(cnty).Should().Be(expected);

    [Fact]
    public void Build_MasterOfRadio_OneCreditPerCountryPerBand()
    {
        var s = Build(C("JA1AAA", "JA", "20m", qrz: true), C("JA2BBB", "JA", "20m", qrz: true), C("JA1AAA", "JA", "40m"),
            C("JT1AA", "JT", "20m", lotw: true));

        var asia = s.MasterOfRadio.Single(r => r.Continent == "AS");
        asia.Worked.Should().Be(3);
        asia.Confirmed.Should().Be(2);
        asia.Reached.Should().BeFalse();
    }

    [Fact]
    public void Build_MasterOfRadio_ReachedAtTheGoal()
    {
        var bands = new[] { "160m", "80m", "60m", "40m", "30m", "20m", "17m", "15m", "12m", "10m", "6m" };
        var sa = TestData.Countries.Entities.Where(e => e.Continent == "SA").Select(e => e.Key).ToList();
        var contacts = sa.SelectMany(k => bands.Select(b => C("X1X", k, b, qrz: true))).Take(30).ToArray();

        var s = Build(contacts);

        var region = s.MasterOfRadio.Single(r => r.Continent == "SA");
        (region.Worked, region.Confirmed, region.Goal).Should().Be((30, 30, 30));
        region.Credits.Should().HaveCount(30).And.OnlyContain(c => c.Confirmed);
        s.MasterOfRadio.Single(r => r.Continent == "SA").Reached.Should().BeTrue();
    }

    [Fact]
    public void Build_HqStations_WorkedThenConfirmed()
    {
        QrzAwardBuilder.Build([C("4U1UN", "4U1U")], TestData.Countries, D).UnHq.Should().Be(AwardItemStatus.Worked);

        var s = Build(C("4U1UN", "4U1U"), C("4U1UN", "4U1U", "40m", qrz: true), C("4U1ITU", "4U1I"));

        s.UnHq.Should().Be(AwardItemStatus.Confirmed);
        s.ItuHq.Should().Be(AwardItemStatus.Worked);
    }

    [Fact]
    public void Build_ThirtyYearsAndFriendship_CountQrzLogbookConfirmationsOnly()
    {
        var contacts = Enumerable.Range(0, 30).Select(i => C("JA1AAA", "JA", qrz: true, on: D.AddMinutes(i)))
            .Concat(Enumerable.Range(0, 10).Select(i => C("JA2BBB", "JA", lotw: true, on: D.AddMinutes(i))))
            .ToArray();

        var s = Build(contacts);

        s.ThirtyYears.Worked.Should().Be(40);
        s.ThirtyYears.Confirmed.Should().Be(30);
        s.ThirtyYears.Reached.Should().BeTrue();
        s.Friendship.Confirmed.Should().Be(30);
        s.QrzConfirmations.Should().Be(30);
    }

    [Fact]
    public void Build_ThirtyYears_LotwOnlyLog_NotReached()
    {
        var s = Build([.. Enumerable.Range(0, 40).Select(i => C("JA1AAA", "JA", lotw: true, on: D.AddMinutes(i)))]);

        s.ThirtyYears.Confirmed.Should().Be(0);
        s.Friendship.Reached.Should().BeFalse();
    }

    [Theory]
    [InlineData("2026-12-29", 2026, true)]
    [InlineData("2026-12-01", 2026, true)]
    [InlineData("2027-02-28", 2026, true)]
    [InlineData("2027-03-01", 2026, false)]
    [InlineData("2026-11-30", 2025, false)]
    [InlineData("2026-06-01", 2025, false)]
    [InlineData("2026-01-15", 2025, true)]
    public void Build_TwelveDays_PicksTheRunningOrLastEdition(string now, int edition, bool inSeason)
    {
        var at = DateTime.SpecifyKind(DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc).AddHours(12);

        var t = BuildAt(at).TwelveDays;

        t.Edition.Should().Be(edition);
        t.StartUtc.Should().Be(new DateTime(edition, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        t.EndUtc.Should().Be(new DateTime(edition + 1, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        t.InSeason.Should().Be(inSeason);
    }

    [Fact]
    public void Build_TwelveDays_CountsDistinctUtcDaysInTheSeasonOnly()
    {
        var now = new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc);
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var contacts = Enumerable.Range(0, 12).Select(i => C("JA1AAA", "JA", qrz: true, on: start.AddDays(i * 3).AddHours(23)))
            .Append(C("JA1AAA", "JA", qrz: true, on: start.AddHours(1)))            // same day as the first
            .Append(C("JA1AAA", "JA", on: start.AddDays(1)))                       // worked, not confirmed
            .Append(C("JA1AAA", "JA", qrz: true, on: start.AddSeconds(-1)))         // 30 Nov, before the season
            .Append(C("JA1AAA", "JA", qrz: true, on: new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc))) // after it
            .ToArray();

        var t = BuildAt(now, contacts).TwelveDays;

        t.WorkedDays.Should().Be(13);
        t.ConfirmedDays.Should().Be(12);
        t.Reached.Should().BeTrue();
    }

    [Fact]
    public void Build_TwelveDays_LeapYearSeasonIncludesTheTwentyNinth()
    {
        var now = new DateTime(2028, 2, 29, 23, 0, 0, DateTimeKind.Utc);

        var t = BuildAt(now, C("JA1AAA", "JA", qrz: true, on: now)).TwelveDays;

        t.Edition.Should().Be(2027);
        t.InSeason.Should().BeTrue();
        t.ConfirmedDays.Should().Be(1);
    }

    [Fact]
    public void Build_Usa250_CountsEachStationOncePerBandInUsEntitiesDuring2026()
    {
        var y = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var s = Build(
            C("K1ABC", "K", "20m", qrz: true, on: y), C("k1abc", "K", "20m", qrz: true, on: y.AddDays(1)), // same station and band
            C("K1ABC", "K", "40m", lotw: true, on: y),                                                      // another band counts
            C("KP4AA", "KP4", on: y), C("KH2AA", "KH2", qrz: true, on: y), C("KH8AA", "KH8", qrz: true, on: y),
            C("KP2AA", "KP2", qrz: true, on: y), C("KL7AA", "KL", qrz: true, on: y), C("KH6AA", "KH6", qrz: true, on: y),
            C("VE3AA", "VE", qrz: true, on: y),                                                             // Canada: no
            C("KH0AA", "KH0", qrz: true, on: y),                                                            // Mariana Is.: not listed
            C("K2ABC", "K", qrz: true, on: new DateTime(2025, 12, 31, 23, 59, 0, DateTimeKind.Utc)),        // 2025: no
            C("K3ABC", "K", qrz: true, on: new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)),            // 2027: no
            C("K4ABC", "K", qrz: true, on: new DateTime(2026, 12, 31, 23, 59, 0, DateTimeKind.Utc)));       // last minute of 2026

        s.Usa250!.Worked.Should().Be(9);
        s.Usa250.Confirmed.Should().Be(8);
    }

    [Theory]
    [InlineData(2026, true)]
    [InlineData(2027, true)]
    [InlineData(2028, false)]
    public void Build_Usa250_ShownThroughTheNextYear(int year, bool shown) =>
        BuildAt(new DateTime(year, 6, 1, 0, 0, 0, DateTimeKind.Utc)).Usa250.Should().Match<AwardProgress?>(p => (p != null) == shown);

    [Fact]
    public void Build_DxWorld_HundredConfirmedReached()
    {
        var contacts = TestData.Countries.Entities.Take(100).Select(e => C("X1X", e.Key, lotw: true)).ToArray();

        var s = Build(contacts);

        s.DxWorld.Confirmed.Should().Be(100);
        s.DxWorld.Reached.Should().BeTrue();
    }

    [Fact]
    public void Build_DeletedOrUnknownEntityKey_NotCountedForDxWorld()
    {
        var s = Build(C("XX1X", "NOPE", qrz: true));

        s.DxWorld.Worked.Should().Be(0);
        s.Continents.Worked.Should().Be(0);
        s.ThirtyYears.Confirmed.Should().Be(1);
    }

    [Fact]
    public void Counts_EachConfirmation_OnlyQrzAndLotwCount()
    {
        QrzAwardBuilder.Counts(C("K1ABC", "K", any: true)).Should().BeFalse();
        QrzAwardBuilder.Counts(C("K1ABC", "K", qrz: true)).Should().BeTrue();
        QrzAwardBuilder.Counts(C("K1ABC", "K", lotw: true)).Should().BeTrue();
    }

    [Theory]
    [InlineData("K", "DC", "MD")]
    [InlineData("K", " dc ", "MD")]
    [InlineData("K", "MT", "MT")]
    [InlineData("K", null, null)]
    [InlineData("KL", null, "AK")]
    [InlineData("VE", "DC", null)]
    public void StateOf_Entities_AsQrzCountsThem(string entity, string? region, string? expected) =>
        QrzAwardBuilder.StateOf(entity, region).Should().Be(expected);

    [Fact]
    public void Build_ItemLists_HoldWhatTheLogHasForEachAward()
    {
        var winter = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        var s = BuildAt(new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc),
            C("K1ABC", "K", qrz: true, grid: "FN42", county: "ma, Middlesex", region: "MA", on: winter),
            C("K2ABC", "K", grid: "FN31", county: "NY,Kings", region: "NY", on: winter.AddDays(1)),
            C("K3ABC", "K", lotw: true, grid: "fn20", region: "PA", on: winter.AddDays(1)));

        s.GridSquared.ConfirmedItems.Select(i => i.Name).Should().Equal("FN20", "FN42");
        s.GridSquared.Unconfirmed.Select(i => i.Name).Should().Equal("FN31");
        s.Counties.ConfirmedItems.Select(i => i.Name).Should().Equal("MA, Middlesex");
        s.Counties.Unconfirmed.Select(i => i.Name).Should().Equal("NY, Kings");
        s.UnitedStates.ConfirmedItems.Select(i => i.Key).Should().Equal("MA", "PA");
        s.UnitedStates.Unconfirmed.Select(i => i.Key).Should().Equal("NY");
        s.TwelveDays.ConfirmedItems.Select(i => i.Key).Should().Equal("2026-12-03", "2026-12-04");
        s.TwelveDays.Unconfirmed.Should().BeEmpty("4 Dec has a confirmed contact as well");
        s.Usa250!.Unconfirmed.Select(i => i.Name).Should().Equal("K2ABC · 20 m");
        s.ThirtyYears.ConfirmedItems.Should().ContainSingle().Which.Name.Should().StartWith("K1ABC · 20 m · 3 Dec 2026");
        s.ThirtyYears.Unconfirmed.Select(i => i.Name).Should().Equal("K2ABC · 20 m · 4 Dec 2026", "K3ABC · 20 m · 4 Dec 2026");
    }

    [Fact]
    public void Build_ThirtyYearsItems_NewestFirst()
    {
        var s = Build(C("JA1AAA", "JA", on: D.AddDays(-2)), C("JA2BBB", "JA", on: D), C("JA3CCC", "JA", on: D.AddDays(-1)));

        s.ThirtyYears.Unconfirmed.Select(i => i.Name[..6]).Should().Equal("JA2BBB", "JA3CCC", "JA1AAA");
    }

    [Fact]
    public void Build_MasterOfRadio_CreditsAndCountriesNotWorked()
    {
        var s = Build(C("JA1AAA", "JA", "40m"), C("JA1AAA", "JA", "20m", lotw: true), C("JA2BBB", "JA", "40m", qrz: true), C("JT1AA", "JT", "20m"));

        var asia = s.MasterOfRadio.Single(r => r.Continent == "AS");
        asia.Credits.Select(c => (c.EntityKey, c.Band, c.Confirmed)).Should().Equal(("JA", "40m", true), ("JA", "20m", true), ("JT", "20m", false));
        asia.NotWorked.Should().NotContain(i => i.Key == "JA" || i.Key == "JT");
        asia.NotWorked.Should().Contain(i => i.Key == "BY");
        s.MasterOfRadio.Single(r => r.Continent == "EU").Credits.Should().BeEmpty();
    }
}
