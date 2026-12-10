// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Rig.Flex;

namespace Ft8Client.Rig.Tests.Flex;

public class FlexRecheckTests
{
    private const string Amp = "0x18E5F0AA";
    private const string TgxlLine = "S0|amplifier 0x2C01D3B4 model=TunerGeniusXL operate=0 bypass=0 tuning=0";
    private static readonly DateTime T0 = new(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc);

    private static FlexAccessories AmpIn(string state) =>
        FlexAccessories.Empty.With(FlexStatusLine.Parse($"S0|amplifier {Amp} model=PowerGeniusXL state={state}")!);

    private static FlexAccessories AmpWithNoState() =>
        FlexAccessories.Empty.With(FlexStatusLine.Parse($"S0|amplifier {Amp} model=PowerGeniusXL")!);

    [Theory]
    [InlineData("FAULT", true)]
    [InlineData("POWERUP", true)]
    [InlineData("SELFCHECK", true)]
    [InlineData("WARMING", true)]
    [InlineData("STANDBY", false)]
    [InlineData("IDLE", false)]
    [InlineData("TRANSMIT_A", false)]
    [InlineData("TRANSMIT_B", false)]
    public void Unsettled_EachState_TrueOnlyForFaultStartingOrUnknown(string state, bool unsettled)
    {
        FlexRecheck.Unsettled(AmpIn(state)).Should().Be(unsettled);
    }

    [Fact]
    public void Unsettled_AmpWithNoStateYet_True()
    {
        FlexRecheck.Unsettled(AmpWithNoState()).Should().BeTrue();
    }

    [Fact]
    public void Unsettled_NothingOrTunerOnly_False()
    {
        FlexRecheck.Unsettled(FlexAccessories.Empty).Should().BeFalse();
        // A tuner in standby (operate=0) is a settled tuner, never an amplifier to ask about.
        FlexRecheck.Unsettled(FlexAccessories.Empty.With(FlexStatusLine.Parse(TgxlLine)!)).Should().BeFalse();
    }

    [Fact]
    public void Unsettled_SecondAmpFaulted_True()
    {
        var two = AmpIn("STANDBY").With(FlexStatusLine.Parse("S0|amplifier 0x1F model=PowerGeniusXL state=FAULT")!);

        FlexRecheck.Unsettled(two).Should().BeTrue();
    }

    [Fact]
    public void Due_Settled_NeverDue()
    {
        var r = new FlexRecheck();

        for (var i = 0; i < 20; i++) r.Due(AmpIn("STANDBY"), T0.AddMinutes(i)).Should().BeFalse();
        r.Asked.Should().Be(0);
    }

    [Fact]
    public void Due_Fault_FirstAskAfterFirstWait()
    {
        var r = new FlexRecheck();
        var fault = AmpIn("FAULT");

        r.Due(fault, T0).Should().BeFalse();
        r.Due(fault, T0.AddSeconds(4.9)).Should().BeFalse();
        r.Due(fault, T0.AddSeconds(5)).Should().BeTrue();
        r.Asked.Should().Be(1);
        r.Due(fault, T0.AddSeconds(5)).Should().BeFalse();
    }

    [Fact]
    public void Due_FaultStays_WaitDoublesUpToLongest()
    {
        var r = new FlexRecheck();
        var fault = AmpIn("FAULT");
        r.Due(fault, T0);
        var at = T0.AddSeconds(5);
        r.Due(fault, at).Should().BeTrue();

        foreach (var gap in new[] { 10, 20, 40, 60, 60 })
        {
            r.Due(fault, at.AddSeconds(gap - 0.5)).Should().BeFalse($"the wait is {gap} s");
            at = at.AddSeconds(gap);
            r.Due(fault, at).Should().BeTrue($"the wait is {gap} s");
        }
        r.Asked.Should().Be(FlexRecheck.Limit);
    }

    [Fact]
    public void Due_LimitReached_StopsAsking()
    {
        var r = new FlexRecheck();
        var fault = AmpIn("FAULT");
        var asks = 0;

        for (var s = 0; s <= 3600; s++)
            if (r.Due(fault, T0.AddSeconds(s))) asks++;

        asks.Should().Be(FlexRecheck.Limit);
    }

    [Fact]
    public void Due_SettlesThenFaultsAgain_StartsAfresh()
    {
        var r = new FlexRecheck();
        var fault = AmpIn("FAULT");
        for (var s = 0; s <= 3600; s++) r.Due(fault, T0.AddSeconds(s));

        r.Due(AmpIn("STANDBY"), T0.AddHours(1)).Should().BeFalse();
        r.Asked.Should().Be(0);

        var later = T0.AddHours(2);
        r.Due(fault, later).Should().BeFalse();
        r.Due(fault, later.AddSeconds(5)).Should().BeTrue();
    }

    [Fact]
    public void Due_ChecksLateAfterLongGap_AsksOnceNotForEveryMissedWait()
    {
        var r = new FlexRecheck();
        var fault = AmpIn("FAULT");
        r.Due(fault, T0);

        r.Due(fault, T0.AddMinutes(10)).Should().BeTrue();
        r.Due(fault, T0.AddMinutes(10)).Should().BeFalse();
        r.Asked.Should().Be(1);
    }

    [Fact]
    public void New_LongestShorterThanFirst_UsesFirst()
    {
        var r = new FlexRecheck(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(1));
        var fault = AmpIn("FAULT");
        r.Due(fault, T0);
        r.Due(fault, T0.AddSeconds(10)).Should().BeTrue();

        r.Due(fault, T0.AddSeconds(19)).Should().BeFalse();
        r.Due(fault, T0.AddSeconds(20)).Should().BeTrue();
    }
}
