// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Integrations.Lotw;

namespace Ft8Client.Integrations.Tests;

/// <summary>How a first LoTW download that will not come in time is split by year.</summary>
public sealed class LotwSweepTests
{
    [Fact]
    public void Part_First_EverythingUpToTenYearsBack()
    {
        LotwSweep.Part(2026, 0).Should().Be(((DateOnly?)null, (DateOnly?)new DateOnly(2016, 12, 31)));
    }

    [Theory]
    [InlineData(1, 2017)]
    [InlineData(5, 2021)]
    [InlineData(10, 2026)]
    public void Part_Later_OneWholeYear(int index, int year)
    {
        LotwSweep.Part(2026, index).Should().Be(((DateOnly?)new DateOnly(year, 1, 1), (DateOnly?)new DateOnly(year, 12, 31)));
    }

    [Fact]
    public void Part_AllOfThem_CoverEveryDayOnceUpToTheEndOfTheStartYear()
    {
        var parts = Enumerable.Range(0, LotwSweep.Count).Select(i => LotwSweep.Part(2026, i)).ToList();

        parts[0].Start.Should().BeNull();
        parts[^1].End.Should().Be(new DateOnly(2026, 12, 31));
        for (var i = 1; i < parts.Count; i++) parts[i].Start.Should().Be(parts[i - 1].End!.Value.AddDays(1), "no gap and no overlap");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(LotwSweep.Count)]
    public void Part_OutOfRange_Throws(int index)
    {
        var act = () => LotwSweep.Part(2026, index);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void BuildUrl_QsoDays_AsksForThem()
    {
        var url = LotwReportClient.BuildUrl("W7LIT", "pw", null, "W7LIT", new DateOnly(2021, 1, 1), new DateOnly(2021, 12, 31));

        url.Should().Contain("qso_startdate=2021-01-01").And.Contain("qso_enddate=2021-12-31").And.Contain("qso_qslsince=1900-01-01");
    }

    [Fact]
    public void BuildUrl_OnlyAnEnd_NoStartDate()
    {
        var url = LotwReportClient.BuildUrl("W7LIT", "pw", null, null, qsoEnd: new DateOnly(2016, 12, 31));

        url.Should().Contain("qso_enddate=2016-12-31").And.NotContain("qso_startdate");
    }

    [Fact]
    public void BuildUrl_NoDays_AsksForNeither() =>
        LotwReportClient.BuildUrl("W7LIT", "pw", "2026-12-01", null).Should().NotContain("qso_startdate").And.NotContain("qso_enddate");

    [Theory]
    [InlineData("<html><body>Username/password incorrect</body></html>")]
    [InlineData("<html>maintenance</html>")]
    public void Parse_NotAReport_NotIncomplete(string page) => LotwReportClient.Parse(page).Incomplete.Should().BeFalse();
}
