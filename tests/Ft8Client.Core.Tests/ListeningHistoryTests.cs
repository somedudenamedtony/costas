// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.History;

namespace Ft8Client.Core.Tests;

public class ListeningHistoryTests
{
    private static ListenedHour L(int day, int hour, string band = "20m", int slots = 100) => new(new DateOnly(2026, 10, day), hour, band, "FT8", slots);

    [Fact]
    public void DaysListened_SeveralHoursOneDay_CountsTheDayOnce()
    {
        var h = new ListeningHistory([L(1, 13), L(1, 14), L(2, 14)]);

        h.DaysListened("20m", 13, 2).Should().Be(2);
        h.DaysListened("20M", 13, 1).Should().Be(1);
    }

    [Fact]
    public void DaysListened_OtherBandOrNoSlots_NotCounted()
    {
        var h = new ListeningHistory([L(1, 13, "17m"), L(2, 13, slots: 0), L(3, 25)]);

        h.DaysListened("20m", 0, 24).Should().Be(0);
        h.Since.Should().Be(new DateOnly(2026, 10, 1));
    }

    [Fact]
    public void Since_Empty_NullAndIsEmpty()
    {
        var h = new ListeningHistory([]);

        h.Since.Should().BeNull();
        h.IsEmpty.Should().BeTrue();
        h.DaysListened("20m", 0, 24).Should().Be(0);
    }

    [Theory]
    [InlineData(23, 23, 2, 1)]
    [InlineData(0, 23, 2, 0)]
    [InlineData(1, 23, 2, -1)]
    [InlineData(5, 0, 24, 1)]
    [InlineData(12, 13, 2, -1)]
    public void WindowDay_WrapsPastMidnight_CountsForTheStartDay(int hour, int start, int width, int expected)
    {
        var day = new DateOnly(2026, 10, 2);

        var result = ListeningHistory.WindowDay(day, hour, start, width);

        if (expected < 0) result.Should().BeNull();
        else result.Should().Be(day.AddDays(expected - 1));
    }
}
