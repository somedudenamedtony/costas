// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Diagnostics;
using System.Text.RegularExpressions;
using Ft8Client.App.Remote;
using FluentAssertions;
using Xunit;

namespace Ft8Client.App.Tests;

/// <summary>
/// The phone page's Radio tab faceplate: the band stepper and the power box. The page's own functions are taken out of
/// index.html and run under node, so these check the shipped script, not a copy.
/// </summary>
public sealed class RemotePageRadioTests
{
    private const string Bands =
        "[{key:'160m',name:'160 m'},{key:'80m',name:'80 m'},{key:'40m',name:'40 m'},{key:'20m',name:'20 m'},{key:'6m',name:'6 m'}]";

    [Theory]
    [InlineData("20m", -1, "40m")]
    [InlineData("20m", 1, "6m")]
    [InlineData("80m", -1, "160m")]
    [InlineData("40m", 2, "6m")]
    public void BandStep_InsideList_NeighbourBand(string band, int step, string expected)
    {
        RemotePageScript.Run("bandStep", $"const r = bandStep({{ band: '{band}', bands: {Bands} }}, {step}); console.log(r ? r.key : 'null');")
            .Should().Be(expected);
    }

    [Theory]
    [InlineData("160m", -1)]
    [InlineData("6m", 1)]
    [InlineData("20m", 3)]
    public void BandStep_PastEitherEnd_Null(string band, int step)
    {
        RemotePageScript.Run("bandStep", $"const r = bandStep({{ band: '{band}', bands: {Bands} }}, {step}); console.log(r ? r.key : 'null');")
            .Should().Be("null");
    }

    [Fact]
    public void BandStep_RadioOffEveryListedBand_Null()
    {
        // The radio's band is the source of truth; on a band the list does not hold, stepping has nowhere to start.
        RemotePageScript.Run("bandStep", $"const s = {{ band: '2190m', bands: {Bands} }}; console.log(String(bandStep(s, 1)) + ',' + String(bandStep(s, -1)));")
            .Should().Be("null,null");
    }

    [Fact]
    public void BandStep_NoBands_Null()
    {
        RemotePageScript.Run("bandStep", "console.log(String(bandStep({ band: '20m', bands: [] }, 1)));").Should().Be("null");
    }

    [Theory]
    [InlineData("25", "send")]
    [InlineData("5", "send")]
    [InlineData("1", "send")]
    [InlineData("74", "send")]
    [InlineData("75", "ask")]
    [InlineData("100", "ask")]
    [InlineData("20", "none")]
    [InlineData("0", "refuse")]
    [InlineData("-5", "refuse")]
    [InlineData("101", "refuse")]
    [InlineData("NaN", "refuse")]
    [InlineData("12.5", "refuse")]
    public void PowerStep_From20Of100_Expected(string watts, string expected)
    {
        RemotePageScript.Run("powerStep", $"console.log(powerStep({{ watts: 20, maxWatts: 100, canChange: true }}, {watts}));").Should().Be(expected);
    }

    [Fact]
    public void PowerStep_DownFromHighPower_SendsWithoutAsking()
    {
        // Asking first is only for going up into the top quarter, not for turning power down.
        RemotePageScript.Run("powerStep", "console.log(powerStep({ watts: 100, maxWatts: 100, canChange: true }, 80));").Should().Be("send");
    }

    [Fact]
    public void Page_RadioTab_UsesFaceplateAndWholeWidth()
    {
        var html = RemotePageScript.Page();
        html.Should().Contain("function faceplate(s, r)");
        html.Should().Contain("document.body.classList.toggle(\"radtab\", t === \"radio\")", "the tab needs the whole width on tablets");
        html.Should().Contain("body.radtab #meter{display:none!important}", "the Meters tile already shows the warning");
        html.Should().NotContain("function powerTile(", "power lives in the faceplate only, not twice");
        html.Should().Contain("modeNames(s).forEach", "the faceplate offers every mode the station has, PSK and RTTY too");
    }
}
