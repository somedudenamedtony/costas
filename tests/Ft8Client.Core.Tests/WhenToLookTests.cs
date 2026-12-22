// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.History;

namespace Ft8Client.Core.Tests;

public class WhenToLookTests
{
    private static readonly DateTime Now = new(2026, 10, 12, 18, 0, 0, DateTimeKind.Utc);

    private static EntityHeardHistory History(params (string Band, int Day, int Hour)[] occasions)
    {
        var h = new ReceiveHistory(TestData.Countries);
        foreach (var (band, day, hour) in occasions) h.Add(new DateTime(2026, 10, day, hour, 10, 0, DateTimeKind.Utc), band, "JT");
        return h.For("JT")!;
    }

    [Fact]
    public void Describe_AlwaysSameBandAndWindow_SaysAlwaysBetween()
    {
        var h = History(("20m", 1, 13), ("20m", 2, 14), ("20m", 3, 13), ("20m", 4, 14), ("20m", 5, 13), ("20m", 6, 14));

        WhenToLook.Describe(h, Now, "Mongolia").Should().Be("Mongolia: heard 6 times, always on 20 m between 13:00 and 15:00 UTC, last heard 6 Oct.");
    }

    [Fact]
    public void Describe_MostlyOneBandUsuallyOneWindow_SaysMostlyAndUsually()
    {
        var h = History(("20m", 1, 13), ("20m", 2, 14), ("20m", 3, 13), ("20m", 4, 14), ("20m", 5, 13), ("17m", 6, 2), ("20m", 7, 14));

        WhenToLook.Describe(h, Now).Should().Be("Heard 7 times, mostly on 20 m, usually 13:00–15:00 UTC, last heard 7 Oct.");
    }

    [Fact]
    public void Describe_NoPattern_SaysSeveralBandsAndDifferentTimes()
    {
        var h = History(("20m", 1, 1), ("40m", 2, 7), ("15m", 3, 13), ("20m", 4, 19), ("10m", 5, 22));

        WhenToLook.Describe(h, Now).Should().Be("Heard 5 times, on several bands, most often 20 m, at different times of day, last heard 5 Oct.");
    }

    [Fact]
    public void Describe_WindowAcrossMidnight_Wraps()
    {
        var h = History(("40m", 1, 23), ("40m", 2, 0), ("40m", 3, 23));

        WhenToLook.Describe(h, Now).Should().Be("Heard 3 times, always on 40 m between 23:00 and 01:00 UTC, last heard 3 Oct.");
    }

    [Fact]
    public void Describe_OnceToday_SaysOnceAndToday()
    {
        var h = new ReceiveHistory(TestData.Countries);
        h.Add(new DateTime(2026, 10, 12, 13, 42, 0, DateTimeKind.Utc), "20m", "JT");

        WhenToLook.Describe(h.For("JT"), Now).Should().Be("Heard once, on 20 m at 13:42 UTC today.");
    }

    [Fact]
    public void Describe_LastYear_IncludesYear()
    {
        var h = new ReceiveHistory(TestData.Countries);
        h.Add(new DateTime(2025, 3, 4, 9, 5, 0, DateTimeKind.Utc), "15m", "JT");

        WhenToLook.Describe(h.For("JT"), Now).Should().Be("Heard once, on 15 m at 09:05 UTC on 4 Mar 2025.");
    }

    [Fact]
    public void Describe_NoHistory_ReturnsNull()
    {
        WhenToLook.Describe(null, Now).Should().BeNull();
    }

    [Fact]
    public void Window_SpreadBeyondFourHours_ReturnsNull()
    {
        var hours = new int[24];
        hours[0] = hours[6] = hours[12] = hours[18] = 1;

        WhenToLook.Window(hours, 4).Should().BeNull();
    }

    private static ListeningHistory Listened(string band, int fromDay, int toDay, params int[] hours) =>
        new([.. Enumerable.Range(fromDay, toDay - fromDay + 1).SelectMany(d => hours.Select(h => new ListenedHour(new DateOnly(2026, 10, d), h, band, "FT8", 120)))]);

    private static IEnumerable<ListenedHour> Hours(string band, int fromDay, int toDay, int hour) =>
        Enumerable.Range(fromDay, toDay - fromDay + 1).Select(d => new ListenedHour(new DateOnly(2026, 10, d), hour, band, "FT8", 120));

    private static EntityHeardHistory SixAfternoons() =>
        History(("20m", 1, 13), ("20m", 2, 14), ("20m", 3, 13), ("20m", 4, 14), ("20m", 5, 13), ("20m", 6, 14));

    [Fact]
    public void Describe_WithListening_SaysDaysHeardOfDaysListened()
    {
        var listening = Listened("20m", 1, 9, 13, 14);

        WhenToLook.Describe(SixAfternoons(), Now, listening: listening).Should().Be(
            "Heard 6 times, always on 20 m between 13:00 and 15:00 UTC, last heard 6 Oct. Heard on 20 m on 6 of the 9 days you listened there between 13:00 and 15:00 UTC.");
    }

    [Fact]
    public void Describe_ListeningOutsideTheWindow_NotCounted()
    {
        var listening = new ListeningHistory([.. Hours("20m", 1, 6, 13), new ListenedHour(new DateOnly(2026, 10, 8), 3, "20m", "FT8", 50),
            new ListenedHour(new DateOnly(2026, 10, 8), 13, "17m", "FT8", 50), new ListenedHour(new DateOnly(2026, 10, 9), 14, "20m", "FT4", 0)]);

        WhenToLook.Describe(SixAfternoons(), Now, listening: listening).Should().EndWith("Heard on 20 m on 6 of the 6 days you listened there between 13:00 and 15:00 UTC.");
    }

    [Fact]
    public void Describe_NeverWatchedTheBandAndWindow_SaysUnwatchedNotEmpty()
    {
        // Listening data starts after the last time Mongolia was heard, and only on 40 m.
        var listening = Listened("40m", 8, 11, 13, 14);

        WhenToLook.Describe(SixAfternoons(), Now, listening: listening).Should().EndWith(
            "You have not listened on 20 m between 13:00 and 15:00 UTC since 8 Oct, so Costas cannot tell whether it is heard there.");
    }

    [Fact]
    public void Describe_HeardBeforeListeningWasRecorded_CountsOnlyDaysSince()
    {
        var listening = Listened("20m", 5, 10, 13, 14);

        WhenToLook.Describe(SixAfternoons(), Now, listening: listening).Should().EndWith("Heard on 20 m on 2 of the 6 days you listened there between 13:00 and 15:00 UTC.");
    }

    [Fact]
    public void Describe_ListenedOnOneDay_SaysTheOnlyDay()
    {
        WhenToLook.Describe(SixAfternoons(), Now, listening: Listened("20m", 6, 6, 14)).Should().EndWith(
            "Heard on 20 m on the only day you listened there between 13:00 and 15:00 UTC.");
        WhenToLook.Describe(SixAfternoons(), Now, listening: Listened("20m", 10, 10, 13)).Should().EndWith(
            "Not heard on 20 m on the only day you listened there between 13:00 and 15:00 UTC.");
    }

    [Fact]
    public void Describe_NoTimePattern_CountsWholeDays()
    {
        var h = History(("20m", 1, 1), ("20m", 2, 7), ("20m", 3, 13), ("20m", 4, 19), ("20m", 5, 22));

        WhenToLook.Describe(h, Now, listening: Listened("20m", 1, 8, 9)).Should().EndWith("Heard on 20 m on 5 of the 8 days you listened there.");
    }

    [Fact]
    public void Describe_WindowAcrossMidnightWithListening_CountsTheNightOnce()
    {
        // Heard 23:10 on 1 Oct and 00:10 on 2 Oct: one night. Listened 23:00-01:00 on the nights of 1 and 2 Oct.
        var h = History(("40m", 1, 23), ("40m", 2, 0), ("40m", 3, 23));
        var listening = new ListeningHistory([new ListenedHour(new DateOnly(2026, 10, 1), 23, "40m", "FT8", 10), new ListenedHour(new DateOnly(2026, 10, 2), 0, "40m", "FT8", 10),
            new ListenedHour(new DateOnly(2026, 10, 2), 23, "40m", "FT8", 10), new ListenedHour(new DateOnly(2026, 10, 3), 23, "40m", "FT8", 10)]);

        WhenToLook.Describe(h, Now, listening: listening).Should().EndWith("Heard on 40 m on 2 of the 3 days you listened there between 23:00 and 01:00 UTC.");
    }

    [Fact]
    public void Describe_ShortHistoryOrNoListening_LeavesExposureOut()
    {
        var once = new ReceiveHistory(TestData.Countries);
        once.Add(new DateTime(2026, 10, 12, 13, 42, 0, DateTimeKind.Utc), "20m", "JT");

        WhenToLook.Describe(once.For("JT"), Now, listening: Listened("20m", 1, 12, 13)).Should().Be("Heard once, on 20 m at 13:42 UTC today.");
        WhenToLook.Describe(SixAfternoons(), Now, listening: new ListeningHistory([])).Should().NotContain("listened");
        WhenToLook.Describe(SixAfternoons() with { Occasions = null }, Now, listening: Listened("20m", 1, 9, 13)).Should().NotContain("listened");
    }

    [Fact]
    public void Describe_MoreDaysHeardThanListened_NeverClaimsMoreThanListened()
    {
        // band_watch missed days the journal has (written apart): 3 days heard in the window but only 2 recorded.
        var listening = Listened("20m", 1, 2, 13, 14);
        var h = History(("20m", 1, 13), ("20m", 2, 14), ("20m", 2, 13));

        WhenToLook.Describe(h, Now, listening: listening).Should().EndWith("Heard on 20 m on 2 of the 2 days you listened there between 13:00 and 15:00 UTC.");
    }
}
