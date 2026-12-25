// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Headless;
using FluentAssertions;
using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.Data.Database;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

/// <summary>Settings › Appearance › Drawing (Linux) and <c>--draw-with-cpu</c>.</summary>
public class DrawWithCpuTests
{
    [Fact]
    public void DrawWithCpu_NewSettings_Off() => new AppearanceOptions().DrawWithCpu.Should().BeFalse();

    [Fact]
    public void DrawWithCpu_OlderSettingsFileWithoutIt_Off()
    {
        var dir = Directory.CreateTempSubdirectory("costas-drawfile");
        try
        {
            var path = Path.Combine(dir.FullName, "settings.json");
            File.WriteAllText(path, """{"Schema":5,"Appearance":{"Theme":"dark"}}""");
            new SettingsStore(path).Load().Appearance.DrawWithCpu.Should().BeFalse();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void DrawWithCpu_Saved_LoadsBack()
    {
        var dir = Directory.CreateTempSubdirectory("costas-drawsave");
        try
        {
            var store = new SettingsStore(Path.Combine(dir.FullName, "settings.json"));
            var s = new AppSettings();
            s.Appearance.DrawWithCpu = true;
            store.Save(s);
            store.Load().Appearance.DrawWithCpu.Should().BeTrue();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void Parse_DrawWithCpu_Set() => CommandLine.Parse(["--draw-with-cpu"]).DrawWithCpu.Should().BeTrue();

    [Fact]
    public void Parse_DrawWithCpuBesideOtherArguments_KeepsThem()
    {
        var c = CommandLine.Parse(["--home", "/tmp/x", "--draw-with-cpu", "--simulate", "rec"]);

        c.DrawWithCpu.Should().BeTrue();
        c.Home.Should().Be("/tmp/x");
        c.SimulateFolder.Should().Be("rec");
    }

    [Fact]
    public void Parse_NoFlag_Off() => CommandLine.Parse(["--home", "/tmp/x"]).DrawWithCpu.Should().BeFalse();

    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    public void UseCpu_FlagSettingAndSystem_OnlyOnLinuxWhenAsked(bool flag, bool setting, bool linux, bool expected)
    {
        var args = new CommandLine { DrawWithCpu = flag };
        var appearance = new AppearanceOptions { DrawWithCpu = setting };

        DrawingChoice.UseCpu(args, appearance, linux).Should().Be(expected);
    }

    [Fact]
    public void Composition_Linux_RedrawsEachChangedPartOnItsOwn()
    {
        var linux = Program.Composition(linux: true);
        linux.Should().NotBeNull();
        linux!.UseRegionDirtyRectClipping.Should().BeTrue();
        linux.MaxDirtyRects.Should().Be(Program.MaxDirtyRects);
    }

    [Fact]
    public void Composition_NotLinux_AvaloniaDefault() => Program.Composition(linux: false).Should().BeNull();

    [Fact]
    public void BuildAvaloniaApp_EitherChoice_Builds()
    {
        Program.BuildAvaloniaApp(drawWithCpu: true).Should().NotBeNull();
        Program.BuildAvaloniaApp(drawWithCpu: false).Should().NotBeNull();
    }

    [Fact]
    public Task Save_DrawWithCpuTicked_StoredAndShownOnlyOnLinux() => WithSettings((host, vm) =>
    {
        vm.CanDrawWithCpu.Should().Be(OperatingSystem.IsLinux());
        vm.DrawWithCpu.Should().BeFalse();
        vm.DrawWithCpu = true;
        vm.SaveCommand.Execute(null);

        vm.Message.Should().BeEmpty();
        host.Settings.Current.Appearance.DrawWithCpu.Should().BeTrue();

        var reopened = new SettingsViewModel(host);
        reopened.DrawWithCpu.Should().BeTrue();
        reopened.DrawWithCpu = false;
        reopened.SaveCommand.Execute(null);
        host.Settings.Current.Appearance.DrawWithCpu.Should().BeFalse();
    });

    private static async Task WithSettings(Action<AppHost, SettingsViewModel> test)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-draw-settings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
        settings.Profile.Callsign = "N0CALL";
        settings.Profile.Grid = "DN40";
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DrawWithCpuTests).Assembly);
            await session.DispatchThenStop(host, () => test(host, new SettingsViewModel(host)), CancellationToken.None);
        }
        finally
        {
            if (database is not null)
            {
                using var connection = database.Open();
                SqliteConnection.ClearPool(connection);
            }
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }
}
