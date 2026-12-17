// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
namespace Ft8Client.App.Tests;

public class CommandLineTests
{
    [Fact]
    public void Parse_Radio_NamesTheRadio() => CommandLine.Parse(["--radio", "IC-9700"]).Radio.Should().Be("IC-9700");

    [Fact]
    public void Parse_Profile_SameAsRadio() => CommandLine.Parse(["--profile", "IC-9700"]).Radio.Should().Be("IC-9700");

    [Fact]
    public void Parse_RadioWithSpaces_Trimmed() => CommandLine.Parse(["--radio", " 2 m rig "]).Radio.Should().Be("2 m rig");

    [Fact]
    public void Parse_NoRadio_MainRadio() => CommandLine.Parse(["--home", "/tmp/x"]).Radio.Should().BeNull();

    [Fact]
    public void Parse_RadioWithoutAName_MainRadio()
    {
        var c = CommandLine.Parse(["--radio", "--simulate"]);

        c.Radio.Should().BeNull();
        c.SimulateFolder.Should().Be("samples");
    }

    [Fact]
    public void Parse_HomeAndRadio_Both()
    {
        var c = CommandLine.Parse(["--home", "/data", "--radio", "IC-705"]);

        c.Home.Should().Be("/data");
        c.Radio.Should().Be("IC-705");
    }
}
