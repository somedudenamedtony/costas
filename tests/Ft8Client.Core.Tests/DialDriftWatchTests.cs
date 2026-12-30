// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using FluentAssertions;
using Ft8Client.Core.Bands;

namespace Ft8Client.Core.Tests;

public class DialDriftWatchTests
{
    private static readonly FrequencyTable Table = new(
    [
        new FrequencyEntry("20m", Mode.Ft8, 14_074_000, 14_000_000, 14_350_000),
        new FrequencyEntry("20m", Mode.Ft4, 14_080_000, 14_000_000, 14_350_000),
        new FrequencyEntry("20m", Mode.Wspr, 14_095_600, 14_000_000, 14_350_000),
        new FrequencyEntry("20m", Mode.Rtty, 14_080_000, 14_000_000, 14_350_000),
        new FrequencyEntry("20m", Mode.Psk31, 14_070_000, 14_000_000, 14_350_000),
        new FrequencyEntry("40m", Mode.Ft8, 7_074_000, 7_000_000, 7_300_000),
    ]);

    private static readonly DateTime T0 = new(2026, 12, 29, 20, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Settled = DialDriftWatch.DefaultSettle;

    // Reads the dial at T0, then again once it has had time to settle; returns the second answer.
    private static DialDrift? Settle(DialDriftWatch watch, long dialHz, Mode mode = Mode.Ft8, string band = "20m", long? chosen = null)
    {
        watch.Update(Table, band, mode, dialHz, chosen, T0);
        return watch.Update(Table, band, mode, dialHz, chosen, T0 + Settled);
    }

    [Fact]
    public void Update_DialSettledBelowUsual_ReportsTheUsualRowAndOffset()
    {
        var drift = Settle(new DialDriftWatch(), 14_073_986);
        drift.Should().NotBeNull();
        drift!.Usual.DialHz.Should().Be(14_074_000);
        drift.DialHz.Should().Be(14_073_986);
        drift.OffsetHz.Should().Be(-14);
    }

    [Fact]
    public void Update_DialSettledAbove_PositiveOffset() =>
        Settle(new DialDriftWatch(), 14_074_500)!.OffsetHz.Should().Be(500);

    [Fact]
    public void Update_OnTheUsualDial_Nothing() =>
        Settle(new DialDriftWatch(), 14_074_000).Should().BeNull();

    [Fact]
    public void Update_OffButNotYetSettled_Nothing()
    {
        var watch = new DialDriftWatch();
        watch.Update(Table, "20m", Mode.Ft8, 14_073_986, null, T0).Should().BeNull();
        watch.Update(Table, "20m", Mode.Ft8, 14_073_986, null, T0 + Settled - TimeSpan.FromMilliseconds(1)).Should().BeNull();
        watch.Update(Table, "20m", Mode.Ft8, 14_073_986, null, T0 + Settled).Should().NotBeNull();
    }

    [Fact]
    public void Update_KnobStillTurning_WaitsUntilTheDialStops()
    {
        // A reading every second, each one a new dial: the notice must not flicker while the operator turns the knob.
        var watch = new DialDriftWatch();
        for (var i = 0; i < 10; i++)
            watch.Update(Table, "20m", Mode.Ft8, 14_074_000 + (i * 100), null, T0 + TimeSpan.FromSeconds(i)).Should().BeNull();
        watch.Update(Table, "20m", Mode.Ft8, 14_074_900, null, T0 + TimeSpan.FromSeconds(9) + Settled).Should().NotBeNull();
    }

    [Fact]
    public void Update_BackOnTheUsualDial_ClearsAtOnce()
    {
        var watch = new DialDriftWatch();
        Settle(watch, 14_073_986).Should().NotBeNull();
        watch.Update(Table, "20m", Mode.Ft8, 14_074_000, null, T0 + Settled + TimeSpan.FromSeconds(1)).Should().BeNull();
    }

    [Fact]
    public void Update_FrequencyTheOperatorChose_Nothing() =>
        Settle(new DialDriftWatch(), 14_090_000, chosen: 14_090_000).Should().BeNull("a frequency picked in Costas (a DXpedition's, say) is not a drift");

    [Fact]
    public void Update_DriftedAwayFromTheChosenDial_Reports() =>
        Settle(new DialDriftWatch(), 14_089_990, chosen: 14_090_000).Should().NotBeNull();

    [Theory]
    [InlineData(Mode.Rtty, 14_081_000)]
    [InlineData(Mode.Psk31, 14_070_500)]
    public void Update_KeyboardMode_Nothing(Mode mode, long dialHz) =>
        Settle(new DialDriftWatch(), dialHz, mode).Should().BeNull("PSK and RTTY operators tune the dial to each station");

    [Fact]
    public void Update_Ft4_UsesTheFt4Row() =>
        Settle(new DialDriftWatch(), 14_074_000, Mode.Ft4)!.Usual.DialHz.Should().Be(14_080_000);

    [Fact]
    public void Update_Wspr_UsesTheWsprRow() =>
        Settle(new DialDriftWatch(), 14_095_000, Mode.Wspr)!.OffsetHz.Should().Be(-600);

    [Fact]
    public void Update_DialOnAnotherBand_Nothing() =>
        Settle(new DialDriftWatch(), 7_074_000).Should().BeNull("a dial on another band is the band-follow's business, not a drift");

    [Fact]
    public void Update_DialOutsideTheAmateurBands_Nothing() =>
        Settle(new DialDriftWatch(), 14_400_000).Should().BeNull("the off-band warning covers a dial outside the bands");

    [Fact]
    public void Update_BandWithNoRowForTheMode_Nothing() =>
        Settle(new DialDriftWatch(), 7_080_000, Mode.Ft4, "40m").Should().BeNull();

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Update_NoDialReported_Nothing(long dialHz) =>
        Settle(new DialDriftWatch(), dialHz).Should().BeNull();

    [Fact]
    public void Update_BandNameInOtherCase_StillMatches() =>
        Settle(new DialDriftWatch(), 14_073_986, band: "20M").Should().NotBeNull();

    [Fact]
    public void Dismiss_SameDial_StaysHidden()
    {
        var watch = new DialDriftWatch();
        Settle(watch, 14_073_986).Should().NotBeNull();
        watch.Dismiss(14_073_986);
        watch.Update(Table, "20m", Mode.Ft8, 14_073_986, null, T0 + TimeSpan.FromMinutes(10)).Should().BeNull();
    }

    [Fact]
    public void Dismiss_DialMovesAgain_ReportsTheNewDial()
    {
        var watch = new DialDriftWatch();
        Settle(watch, 14_073_986);
        watch.Dismiss(14_073_986);
        var later = T0 + TimeSpan.FromMinutes(1);
        watch.Update(Table, "20m", Mode.Ft8, 14_073_970, null, later).Should().BeNull();
        watch.Update(Table, "20m", Mode.Ft8, 14_073_970, null, later + Settled).Should().NotBeNull();
    }

    [Fact]
    public void Dismiss_DialMovesAwayAndBack_ReportsAgain()
    {
        var watch = new DialDriftWatch();
        Settle(watch, 14_073_986);
        watch.Dismiss(14_073_986);
        var later = T0 + TimeSpan.FromMinutes(1);
        watch.Update(Table, "20m", Mode.Ft8, 14_074_000, null, later);
        watch.Update(Table, "20m", Mode.Ft8, 14_073_986, null, later + TimeSpan.FromSeconds(1));
        watch.Update(Table, "20m", Mode.Ft8, 14_073_986, null, later + TimeSpan.FromSeconds(1) + Settled).Should().NotBeNull(
            "a dismissal lasts only until the dial moves");
    }

    [Fact]
    public void Constructor_ZeroSettle_ReportsOnTheFirstReading() =>
        new DialDriftWatch(TimeSpan.Zero).Update(Table, "20m", Mode.Ft8, 14_073_986, null, T0).Should().NotBeNull();

    [Fact]
    public void Update_NullTable_Throws() =>
        FluentActions.Invoking(() => new DialDriftWatch().Update(null!, "20m", Mode.Ft8, 14_074_000, null, T0)).Should().Throw<ArgumentNullException>();
}
