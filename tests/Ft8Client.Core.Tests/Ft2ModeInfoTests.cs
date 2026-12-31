// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Ft2;

namespace Ft8Client.Core.Tests;

public class Ft2ModeInfoTests
{
    [Fact]
    public void SlotLength_Ft2_Is3750Ms() => ModeInfo.SlotLength(Mode.Ft2).Should().Be(TimeSpan.FromMilliseconds(3_750));

    [Fact]
    public void TxEnd_Ft2_IsTxStartPlus105SymbolsOf24Ms() => ModeInfo.TxEnd(Mode.Ft2).Should().Be(TimeSpan.FromMilliseconds(300 + 2_520));

    [Fact]
    public void TxEnd_Ft2LateByTheAutomaticCap_StillInsideTheSlot() =>
        (ModeInfo.TxEnd(Mode.Ft2) + Ft2Timing.LateStartCap).Should().BeLessThan(ModeInfo.SlotLength(Mode.Ft2));

    [Fact]
    public void SlotsPerDay_Ft2_EvenSoParityAlternatesAcrossMidnight() =>
        (TimeSpan.FromDays(1).Ticks % (2 * ModeInfo.SlotLength(Mode.Ft2).Ticks)).Should().Be(0);

    [Fact]
    public void SlotHelpers_Ft2_Values()
    {
        ModeInfo.IsSlotted(Mode.Ft2).Should().BeTrue();
        ModeInfo.HasSlots(Mode.Ft2).Should().BeTrue();
        ModeInfo.IsKeyboard(Mode.Ft2).Should().BeFalse();
        ModeInfo.Slotted(Mode.Ft2).Should().Be(Mode.Ft2);
        ModeInfo.Separator(Mode.Ft2).Should().Be('*');
        ModeInfo.Name(Mode.Ft2).Should().Be("FT2");
        ModeInfo.TxStartMilliseconds(Mode.Ft2).Should().Be(300);
        ModeInfo.TxMilliseconds(Mode.Ft2).Should().Be(2_520);
        ModeInfo.OccupiedBandwidthHz(Mode.Ft2).Should().Be(175);
    }

    [Fact]
    public void Samples_Ft2_RecordsLeadPlusOneDecodeAndHandsJt9AnFt4Buffer()
    {
        ModeInfo.RecordSamples(Mode.Ft2).Should().Be(1_200 + 36_288);
        ModeInfo.DecoderSamples(Mode.Ft2).Should().Be(72_576, "the stretched FT2 audio fills one FT4 decode");
        Ft2Stretch.Ft4Samples.Should().Be(ModeInfo.DecoderSamples(Mode.Ft4));
    }

    [Fact]
    public void CaptureCutoff_Ft2_AfterTheRecordingAndBeforeTheNextSlot()
    {
        Ft2Timing.CaptureCutoff.Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(Ft2Timing.RecordSamples / (double)Ft2Timing.SampleRate));
        Ft2Timing.CaptureCutoff.Should().BeLessThan(ModeInfo.SlotLength(Mode.Ft2));
    }

    [Fact]
    public void CommandStartCap_Ft2_KeepsTheSecondSyncBlock()
    {
        // Symbols 34 to 37 hold the second Costas array; a late start must leave it in the message.
        var secondSync = TimeSpan.FromSeconds(34 * Ft2Timing.SymbolSeconds);
        Ft2Timing.CommandStartCap.Should().BeLessThan(secondSync);
        Ft2Timing.CommandStartCap.Should().BeGreaterThanOrEqualTo(Ft2Timing.LateStartCap);
        Ft2Timing.MaxMissing.Should().BeLessThan(secondSync);
        (Ft2Timing.CommandStartCap + TimeSpan.FromMilliseconds(200)).Should().BeLessThanOrEqualTo(Ft2Timing.MaxMissing, "with the usual PTT lead");
    }

    [Fact]
    public void Adif_Ft2_IsMfskWithSubmodeFt2() => ModeInfo.Adif(Mode.Ft2).Should().Be(("MFSK", "FT2"));

    [Theory]
    [InlineData(Mode.Ft8, true)]
    [InlineData(Mode.Ft4, true)]
    [InlineData(Mode.Ft2, false)]
    [InlineData(Mode.Psk31, false)]
    [InlineData(Mode.Rtty, false)]
    [InlineData(Mode.Wspr, false)]
    public void HasFoxHound_EachMode_OnlyFt8AndFt4(Mode mode, bool expected) => ModeInfo.HasFoxHound(mode).Should().Be(expected);

    [Theory]
    [InlineData("ft2")]
    [InlineData("FT2")]
    public void TryParse_Ft2_Parses(string text)
    {
        ModeInfo.TryParse(text, out var mode).Should().BeTrue();
        mode.Should().Be(Mode.Ft2);
    }

    [Fact]
    public void Operable_Ft2_ListedAfterFt4() =>
        ModeInfo.Operable.Should().ContainInOrder(Mode.Ft8, Mode.Ft4, Mode.Ft2);

    [Fact]
    public void Mode_ExistingValues_Unchanged()
    {
        // Settings and the log store the enum by name, but keep the numbers of the older modes stable all the same.
        ((int)Mode.Ft8).Should().Be(0);
        ((int)Mode.Ft4).Should().Be(1);
        ((int)Mode.Ft2).Should().Be(6);
    }
}
