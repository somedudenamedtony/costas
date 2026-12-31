// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Bands;
using Ft8Client.Core.Cluster;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Transmit;

namespace Ft8Client.Core.Tests;

/// <summary>FT2 in the log keys, log filters, cluster filter and transmit offset picker.</summary>
public class Ft2LogAndSpotTests
{
    private static readonly FrequencyTable Table = new(
    [
        new FrequencyEntry("20m", Mode.Ft8, 14_074_000, 14_000_000, 14_350_000),
        new FrequencyEntry("20m", Mode.Ft4, 14_080_000, 14_000_000, 14_350_000),
        new FrequencyEntry("20m", Mode.Ft2, 14_084_000, 14_000_000, 14_350_000),
    ]);

    private static ClusterSpot Spot(long hz, string comment) => new("K1ABC", hz, "DL1ABC", comment, DateTime.UnixEpoch);

    [Theory]
    [InlineData("MFSK", "FT2", "FT2")]
    [InlineData("mfsk", "ft2", "FT2")]
    [InlineData("FT2", null, "FT2")]
    [InlineData("MFSK", "FT4", "FT4")]
    [InlineData("MFSK", "JS8", "MFSK")]
    public void Of_MfskSubmodes_Ft2AndFt4KeyedByTheirOwnName(string mode, string? submode, string key) =>
        LogModeKey.Of(mode, submode).Should().Be(key);

    [Fact]
    public void Of_Ft2AndFt4_DifferentKeys() => LogModeKey.Of("MFSK", "FT2").Should().NotBe(LogModeKey.Of("MFSK", "FT4"));

    [Fact]
    public void Choices_Ft2_ListedAfterFt4() => ModeGroups.Choices.Should().ContainInOrder("FT8", "FT4", "FT2");

    [Theory]
    [InlineData("FT2", "FT2", true)]
    [InlineData("FT2", "FT4", false)]
    [InlineData("FT4", "FT2", false)]
    [InlineData(ModeGroups.AllDigital, "FT2", true)]
    public void Matches_Ft2Key_OnlyFt2AndAllDigital(string choice, string key, bool expected) =>
        ModeGroups.Matches(choice, key).Should().Be(expected);

    [Fact]
    public void MfskSubmodes_HoldFt4AndFt2() => ModeGroups.MfskSubmodes.Should().BeEquivalentTo(["FT4", "FT2"]);

    [Theory]
    [InlineData("FT2 -05dB from JO46 814Hz", "FT2")]
    [InlineData("ft2 cq", "FT2")]
    public void ModeNamed_Ft2Comment_IsFt2(string comment, string expected) => ClusterModeFilter.ModeNamed(comment).Should().Be(expected);

    [Fact]
    public void ModeName_Ft2_IsFt2() => ClusterModeFilter.ModeName(Mode.Ft2).Should().Be("FT2");

    [Fact]
    public void Matches_Ft2Spots_CommentFirstThenFt2DialWindow()
    {
        ClusterModeFilter.Matches(Spot(14_074_500, "FT2"), Mode.Ft2, Table).Should().BeTrue("the comment decides");
        ClusterModeFilter.Matches(Spot(14_084_500, "FT8"), Mode.Ft2, Table).Should().BeFalse();
        ClusterModeFilter.Matches(Spot(14_084_500, "FT2"), Mode.Ft4, Table).Should().BeFalse();
        ClusterModeFilter.Matches(Spot(14_085_900, ""), Mode.Ft2, Table).Should().BeTrue("inside the FT2 dial window");
        ClusterModeFilter.Matches(Spot(14_090_000, ""), Mode.Ft2, Table).Should().BeFalse("past the FT2 dial window");
    }

    [Fact]
    public void Choose_Ft2CurrentOffsetClear_Kept() =>
        TxOffsetPicker.Choose([[600], [2400]], Mode.Ft2, 1500).Should().Be(new TxOffsetChoice(1500, true));

    [Fact]
    public void Choose_Ft2_CurrentOffsetOverlappedByThe175HzSignal_Moves()
    {
        // A station 150 Hz above: clear of an FT8 or FT4 signal at 1500, but under FT2's 175 Hz.
        TxOffsetPicker.Choose([[1650]], Mode.Ft4, 1500).OffsetHz.Should().Be(1500);
        TxOffsetPicker.Choose([[1650]], Mode.Ft2, 1500).OffsetHz.Should().NotBe(1500);
    }

    [Fact]
    public void Choose_Ft2_GapNarrowerThanItsSignalNeverChosen()
    {
        // Stations every 300 Hz with 125 Hz gaps between FT2 signals (wide enough for FT4, not for FT2), and one wide gap.
        int[] busy = [200, 500, 800, 1100, 1400, 1700, 2000];
        var c = TxOffsetPicker.Choose([busy, busy, busy, busy], Mode.Ft2, 1520);

        c.Clear.Should().BeTrue();
        c.OffsetHz.Should().BeGreaterThanOrEqualTo(2175, "only the gap above the last signal fits 175 Hz");
        (c.OffsetHz + 175).Should().BeLessThanOrEqualTo(TxOffsetPicker.HighHz);
    }

    [Fact]
    public void Choose_Ft2NoGapWideEnough_KeepsOffsetAndSaysBusy()
    {
        var busy = Enumerable.Range(0, 20).Select(i => 200 + i * 130).ToArray();
        var c = TxOffsetPicker.Choose([busy], Mode.Ft2, 1500);

        c.Should().Be(new TxOffsetChoice(1500, false));
    }
}
