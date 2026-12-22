// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Decoding;
using Ft8Client.Core.Geo;
using Ft8Client.Core.Keyboard;
using Ft8Client.Core.Messages;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;
using Ft8Client.Core.Time;

namespace Ft8Client.Core.Tests;

/// <summary>
/// Distance and bearing come only from a grid (sent on the air or from a callsign lookup), never from the country
/// file's centre point, which for a large country is hundreds of miles from a station next door.
/// </summary>
public class StationDistanceTests
{
    private static readonly DateTime T0 = new(2026, 1, 4, 2, 50, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Slot = TimeSpan.FromSeconds(15);

    private static StationTracker NewTracker(string? myGrid = "DN40") => new("W7LIT", myGrid, TestData.Countries, Mode.Ft8);

    private static HeardMessage H(DateTime slot, string text) => HeardMessage.From(new Decode(slot, -10, 0.1, 1200, text, false));

    private static DateTime S(int n) => T0 + n * Slot;

    private static double Km(string from, string to) => GreatCircle.DistanceKm(Grid.ToLatLon(from)!.Value, Grid.ToLatLon(to)!.Value);

    [Fact]
    public void ApplySlot_LocalStationWithoutGrid_NoDistanceOrBearing()
    {
        var t = NewTracker();
        t.ApplySlot(S(1), [H(S(1), "K7XYZ K7ABC -05")]);

        var s = t.Find("K7ABC")!;
        s.Entity!.Entity.Key.Should().Be(Entity.UsaKey, "the country is still known");
        s.DistanceKm.Should().BeNull("the middle of the USA is not where a local station is");
        s.Bearing.Should().BeNull();
        StationText.Distance(s, DistanceUnit.Miles).Should().BeEmpty();
        StationText.Where(s, DistanceUnit.Miles).Should().Be("USA");
    }

    [Fact]
    public void ApplySlot_DxStationWithoutGrid_NoDistanceOrBearing()
    {
        var t = NewTracker();
        t.ApplySlot(S(1), [H(S(1), "W1AW JA1XYZ R-12")]);

        var s = t.Find("JA1XYZ")!;
        s.Entity.Should().NotBeNull();
        s.DistanceKm.Should().BeNull();
        s.Bearing.Should().BeNull();
    }

    [Fact]
    public void ApplySlot_LocalStationSendsGrid_DistanceFromItsGrid()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ K7ABC DN41")]);

        var s = t.Find("K7ABC")!;
        s.DistanceKm.Should().BeApproximately(Km("DN40", "DN41"), 0.001);
        s.DistanceKm.Should().BeLessThan(200, "the next grid square north is about 111 km away");
        s.Bearing.Should().Be(0);
    }

    [Fact]
    public void ApplySlot_GridLaterReplacesNoDistance()
    {
        var t = NewTracker();
        t.ApplySlot(S(1), [H(S(1), "K7XYZ K7ABC -05")]);
        t.Find("K7ABC")!.DistanceKm.Should().BeNull();

        t.ApplySlot(S(2), [H(S(2), "CQ K7ABC DN41")]);

        t.Find("K7ABC")!.DistanceKm.Should().BeApproximately(Km("DN40", "DN41"), 0.001);
    }

    [Fact]
    public void ApplySlot_ReportAfterGrid_KeepsGridDistance()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ K7ABC DN41")]);
        t.ApplySlot(S(2), [H(S(2), "K7XYZ K7ABC R-07")]);

        var s = t.Find("K7ABC")!;
        s.Grid.Should().Be("DN41");
        s.DistanceKm.Should().BeApproximately(Km("DN40", "DN41"), 0.001);
    }

    [Fact]
    public void SetLookup_GridForStationWithoutOne_DistanceFromLookupGrid()
    {
        var t = NewTracker();
        t.ApplySlot(S(1), [H(S(1), "K7XYZ K7ABC -05")]);

        t.SetLookup("K7ABC", "DN40ab", "UT");

        var s = t.Find("K7ABC")!;
        s.DistanceKm.Should().BeApproximately(Km("DN40", "DN40AB"), 0.001);
        s.Bearing.Should().NotBeNull();
    }

    [Fact]
    public void SetLookup_BeforeHeard_DistanceFromLookupGridWhenHeard()
    {
        var t = NewTracker();
        t.SetLookup("K7ABC", "DN41", "UT");

        t.ApplySlot(S(1), [H(S(1), "K7XYZ K7ABC -05")]);

        t.Find("K7ABC")!.DistanceKm.Should().BeApproximately(Km("DN40", "DN41"), 0.001);
    }

    [Fact]
    public void SetLookup_StationSentOwnGrid_SentGridWins()
    {
        var t = NewTracker();
        t.ApplySlot(S(0), [H(S(0), "CQ K7ABC DN41")]);

        t.SetLookup("K7ABC", "FN42", "MA");

        var s = t.Find("K7ABC")!;
        s.Grid.Should().Be("DN41");
        s.DistanceKm.Should().BeApproximately(Km("DN40", "DN41"), 0.001);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("XX")]
    [InlineData("not a grid")]
    public void SetLookup_NoUsableGrid_StillNoDistance(string? grid)
    {
        var t = NewTracker();
        t.ApplySlot(S(1), [H(S(1), "K7XYZ K7ABC -05")]);

        t.SetLookup("K7ABC", grid, "UT");

        var s = t.Find("K7ABC")!;
        s.DistanceKm.Should().BeNull();
        s.Bearing.Should().BeNull();
        s.Region.Should().Be("UT");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ZZ99")]
    public void ApplySlot_MyGridUnknown_NoDistance(string? myGrid)
    {
        var t = NewTracker(myGrid);
        t.ApplySlot(S(0), [H(S(0), "CQ K7ABC DN41")]);

        var s = t.Find("K7ABC")!;
        s.Grid.Should().Be("DN41");
        s.DistanceKm.Should().BeNull();
        s.Bearing.Should().BeNull();
    }

    [Fact]
    public void SetMyStation_NewGrid_DistancesWorkedOutAgain()
    {
        var t = NewTracker(null);
        t.ApplySlot(S(0), [H(S(0), "CQ K7ABC DN41")]);
        t.Find("K7ABC")!.DistanceKm.Should().BeNull();

        t.SetMyStation("W7LIT", "DN40");
        t.Find("K7ABC")!.DistanceKm.Should().BeApproximately(Km("DN40", "DN41"), 0.001);

        t.SetMyStation("W7LIT", "FN42");
        t.Find("K7ABC")!.DistanceKm.Should().BeApproximately(Km("FN42", "DN41"), 0.001);
        t.Find("K7ABC")!.Bearing.Should().Be(GreatCircle.BearingDegrees(Grid.ToLatLon("FN42")!.Value, Grid.ToLatLon("DN41")!.Value));

        t.SetMyStation("W7LIT", null);
        t.Find("K7ABC")!.DistanceKm.Should().BeNull();
        t.Find("K7ABC")!.Bearing.Should().BeNull();
    }

    [Fact]
    public void SetMyStation_StationWithoutGrid_StaysWithoutDistance()
    {
        var t = NewTracker();
        t.ApplySlot(S(1), [H(S(1), "K7XYZ K7ABC -05")]);

        t.SetMyStation("W7LIT", "FN42");

        t.Find("K7ABC")!.DistanceKm.Should().BeNull();
    }

    [Fact]
    public void ApplyText_KeyboardStationWithoutGrid_NoDistanceUntilLookup()
    {
        var t = new StationTracker("W7LIT", "DN40", TestData.Countries, Mode.Psk31);
        t.ApplyText(new TextHeard("K7ABC", null, true, true, "CQ CQ DE K7ABC", T0, 1000, 10));
        t.Find("K7ABC")!.DistanceKm.Should().BeNull();

        t.SetLookup("K7ABC", "DN41", "UT");

        t.Find("K7ABC")!.DistanceKm.Should().BeApproximately(Km("DN40", "DN41"), 0.001);
    }
}
