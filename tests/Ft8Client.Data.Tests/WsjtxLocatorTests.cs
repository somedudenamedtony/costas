// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Wsjtx;

namespace Ft8Client.Data.Tests;

public sealed class WsjtxLocatorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "costas-wsjtxloc-" + Guid.NewGuid().ToString("N"));

    private string Settings => Path.Combine(_dir, "config");

    private string Data => Path.Combine(_dir, "data");

    public WsjtxLocatorTests()
    {
        Directory.CreateDirectory(Settings);
        Directory.CreateDirectory(Data);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Find_PlainAndRigNamed_PlainFirstWithFolders()
    {
        File.WriteAllText(Path.Combine(Settings, "WSJT-X.ini"), "");
        File.WriteAllText(Path.Combine(Settings, "WSJT-X - IC-9700.ini"), "");
        File.WriteAllText(Path.Combine(Settings, "WSJT-X backup.ini"), "");
        File.WriteAllText(Path.Combine(Settings, "WSJT-X - .ini"), "");
        Directory.CreateDirectory(Path.Combine(Data, "WSJT-X"));
        Directory.CreateDirectory(Path.Combine(Data, "WSJT-X - IC-7300"));
        Directory.CreateDirectory(Path.Combine(Data, "WSJT-Xtra"));

        var found = WsjtxLocator.Find(Settings, Data);

        found.Select(f => f.Name).Should().Equal("WSJT-X", "WSJT-X - IC-7300", "WSJT-X - IC-9700");
        found[0].SettingsFile.Should().Be(Path.Combine(Settings, "WSJT-X.ini"));
        found[0].DataFolder.Should().Be(Path.Combine(Data, "WSJT-X"));
        found[0].RigName.Should().BeNull();
        found[1].SettingsFile.Should().BeNull();
        found[1].RigName.Should().Be("IC-7300");
        found[2].DataFolder.Should().BeNull();
        found[2].RigName.Should().Be("IC-9700");
    }

    [Fact]
    public void Find_MissingFolders_Empty()
    {
        WsjtxLocator.Find(Path.Combine(_dir, "nope"), Path.Combine(_dir, "nope2")).Should().BeEmpty();
    }

    [Fact]
    public void LogFile_OnlyWhenThere()
    {
        var folder = Path.Combine(Data, "WSJT-X");
        Directory.CreateDirectory(folder);
        var install = new WsjtxInstall("WSJT-X", null, folder);
        install.LogFile.Should().BeNull();
        File.WriteAllText(Path.Combine(folder, WsjtxLocator.LogFileName), "");
        install.LogFile.Should().Be(Path.Combine(folder, WsjtxLocator.LogFileName));
        new WsjtxInstall("WSJT-X", null, null).LogFile.Should().BeNull();
    }

    [Theory]
    [InlineData("WSJT-X", true)]
    [InlineData("WSJT-X - FT-991A", true)]
    [InlineData("WSJT-X - ", false)]
    [InlineData("WSJT-X-old", false)]
    [InlineData("wsjt-x", false)]
    public void IsAppName_OnlyNamesWsjtxGives(string name, bool expected) => WsjtxLocator.IsAppName(name).Should().Be(expected);

    [Fact]
    public void DefaultRoots_NotEmpty()
    {
        WsjtxLocator.DefaultSettingsRoot().Should().NotBeNullOrEmpty();
        WsjtxLocator.DefaultDataRoot().Should().NotBeNullOrEmpty();
    }
}
