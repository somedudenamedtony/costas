// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.App.Services;
using Ft8Client.Core;

namespace Ft8Client.App.Tests;

public class OperatingUsageStatsTests
{
    [Fact]
    public void Reset_InteractionMinutesAreDistinctAndWindowCountsDoNotRepeat()
    {
        var stats = new OperatingUsageStats();
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        stats.Operator(now);
        stats.Operator(now.AddSeconds(20));
        stats.Operator(now.AddMinutes(3));
        for (var i = 0; i < 24; i++) stats.Received(Mode.Ft8);
        stats.Transmitted();
        stats.Logged();

        var p = stats.Reset();
        p["interaction_minutes"].Should().Be(2);
        p["receive_slot_time"].Should().Be("5-30m");
        p["tx_starts"].Should().Be(1);
        p["contacts"].Should().Be(1);

        stats.Reset()["interaction_minutes"].Should().Be(0);
        stats.Reset()["contacts"].Should().Be(0);
    }
}
