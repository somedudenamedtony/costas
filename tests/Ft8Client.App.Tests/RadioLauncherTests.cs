// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.App.Services;

namespace Ft8Client.App.Tests;

public class RadioLauncherTests
{
    [Fact]
    public void Arguments_MainRadio_None() => RadioLauncher.Arguments(null, null).Should().BeEmpty();

    [Fact]
    public void Arguments_RadioAndHome_Both() =>
        RadioLauncher.Arguments("IC 9700", "/data").Should().Equal("--home", "/data", "--radio", "IC 9700");

    [Fact]
    public void StartInfo_Program_RunsItWithTheRadio()
    {
        var exe = Path.Combine(Path.GetTempPath(), "app", "Costas.exe");

        var psi = RadioLauncher.StartInfo("IC-9700", null, exe, Path.Combine(Path.GetTempPath(), "app", "Costas.dll"), null);

        psi.FileName.Should().Be(exe);
        psi.ArgumentList.Should().Equal("--radio", "IC-9700");
        psi.UseShellExecute.Should().BeFalse();
    }

    [Fact]
    public void StartInfo_DevelopmentBuild_RunsTheDllThroughDotnet()
    {
        var psi = RadioLauncher.StartInfo("IC-9700", null, "/usr/share/dotnet/dotnet", "/src/Costas.dll", null);

        psi.FileName.Should().Be("/usr/share/dotnet/dotnet");
        psi.ArgumentList.Should().Equal("/src/Costas.dll", "--radio", "IC-9700");
    }

    [Fact]
    public void StartInfo_AppImage_RunsTheAppImage()
    {
        var psi = RadioLauncher.StartInfo(null, "/data", "/tmp/.mount_Costas/usr/bin/Costas", "/tmp/.mount_Costas/usr/bin/Costas.dll", "/home/me/Costas.AppImage");

        psi.FileName.Should().Be("/home/me/Costas.AppImage", "the running copy's own mount goes when it ends");
        psi.ArgumentList.Should().Equal("--home", "/data");
    }
}
