// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Engine;
using Ft8Client.Core;

namespace Ft8Client.App.Tests;

/// <summary>FT2's tighter transmit timing limits; FT8 and FT4 keep theirs.</summary>
public class SessionConfigFt2Tests
{
    [Theory]
    [InlineData(5000, 550)]
    [InlineData(550, 550)]
    [InlineData(500, 500)]
    [InlineData(0, 0)]
    public void CommandStartLimitFor_Ft2_CappedAt550Ms(int setMs, int expectedMs) =>
        new SessionConfig { CommandStartLimit = TimeSpan.FromMilliseconds(setMs) }
            .CommandStartLimitFor(Mode.Ft2).Should().Be(TimeSpan.FromMilliseconds(expectedMs));

    [Theory]
    [InlineData(1000, 400)]
    [InlineData(400, 400)]
    [InlineData(250, 250)]
    public void LateStartLimitFor_Ft2_CappedAt400Ms(int setMs, int expectedMs) =>
        new SessionConfig { LateStartLimit = TimeSpan.FromMilliseconds(setMs) }
            .LateStartLimitFor(Mode.Ft2).Should().Be(TimeSpan.FromMilliseconds(expectedMs));

    [Theory]
    [InlineData(Mode.Ft8)]
    [InlineData(Mode.Ft4)]
    public void LateStartLimitFor_Ft8AndFt4_UsesSetting(Mode mode) =>
        new SessionConfig { LateStartLimit = TimeSpan.FromSeconds(1) }.LateStartLimitFor(mode).Should().Be(TimeSpan.FromSeconds(1));

    [Theory]
    [InlineData(2.0, 0.5)]
    [InlineData(0.3, 0.3)]
    public void ClockBlockSecondsFor_Ft2_NeverMoreThanHalfASecond(double set, double expected) =>
        new SessionConfig { ClockBlockSeconds = set }.ClockBlockSecondsFor(Mode.Ft2).Should().Be(expected);

    [Theory]
    [InlineData(Mode.Ft8)]
    [InlineData(Mode.Ft4)]
    public void ClockBlockSecondsFor_Ft8AndFt4_UsesSetting(Mode mode) =>
        new SessionConfig { ClockBlockSeconds = 2.0 }.ClockBlockSecondsFor(mode).Should().Be(2.0);

    [Fact]
    public void CommandStartLimitFor_Ft2DefaultPttLead_LeavesOutAtMostTheMeasuredLimit()
    {
        var c = new SessionConfig();
        (c.CommandStartLimitFor(Mode.Ft2) + c.PttLead).Should().BeLessThanOrEqualTo(Ft8Client.Core.Ft2.Ft2Timing.MaxMissing);
        (c.AutoStartLimitFor(Mode.Ft2) + c.PttLead).Should().BeLessThanOrEqualTo(Ft8Client.Core.Ft2.Ft2Timing.MaxMissing);
    }

    [Fact]
    public void AutoStartLimitFor_Ft2_FixedCapWhateverTheClickSetting() =>
        new SessionConfig { CommandStartLimit = TimeSpan.Zero, LateStartLimit = TimeSpan.FromSeconds(1) }
            .AutoStartLimitFor(Mode.Ft2).Should().Be(TimeSpan.FromMilliseconds(550));

    [Theory]
    [InlineData(Mode.Ft8)]
    [InlineData(Mode.Ft4)]
    public void AutoStartLimitFor_Ft8AndFt4_LateStartLimit(Mode mode) =>
        new SessionConfig { LateStartLimit = TimeSpan.FromMilliseconds(800) }.AutoStartLimitFor(mode).Should().Be(TimeSpan.FromMilliseconds(800));

    [Theory]
    [InlineData(Mode.Ft8, false, false)]
    [InlineData(Mode.Ft4, false, false)]
    [InlineData(Mode.Ft2, false, true)]
    [InlineData(Mode.Ft8, true, true)]
    [InlineData(Mode.Ft2, true, true)]
    public void AlignsLateStart_ModeAndCommand_OnlyCommandsOrFt2(Mode mode, bool command, bool expected) =>
        SessionConfig.AlignsLateStart(mode, command).Should().Be(expected);

    [Fact]
    public void CommandStartLimitFor_Ft4_StillThreeSeconds() =>
        new SessionConfig { CommandStartLimit = TimeSpan.FromSeconds(5) }.CommandStartLimitFor(Mode.Ft4).Should().Be(TimeSpan.FromSeconds(3));
}
