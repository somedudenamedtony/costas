// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Data.Database;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

/// <summary>
/// Issue #311: on Linux, after a run that did not close properly, Costas offers to draw with the CPU, so an operator whose
/// screen froze need not know the setting exists.
/// </summary>
public class DrawingOfferTests
{
    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, false, false)]
    public void Offer_SystemLastRunAndDrawing_OnlyOnLinuxAfterABadExitWhenNotDrawingWithCpu(bool linux, bool badly, bool cpu, bool expected) =>
        DrawingChoice.Offer(linux, badly, cpu).Should().Be(expected);

    [Fact]
    public void DrawingOffer_NotShown_Hidden() => new DrawingOfferViewModel(false, () => { }).Visible.Should().BeFalse();

    [Fact]
    public void TurnOn_Shown_SavesOnceAndSaysItTakesEffectNextStart()
    {
        var saves = 0;
        var vm = new DrawingOfferViewModel(true, () => saves++);
        vm.Visible.Should().BeTrue();
        vm.Text.Should().Contain("did not close properly");

        vm.TurnOnCommand.Execute(null);
        vm.TurnOnCommand.Execute(null);

        saves.Should().Be(1);
        vm.Done.Should().BeTrue();
        vm.Visible.Should().BeTrue("the bar stays to say what happens next");
        vm.Text.Should().Contain("next time it starts").And.Contain("Settings");
    }

    [Fact]
    public void Dismiss_Shown_HidesWithoutSaving()
    {
        var saves = 0;
        var vm = new DrawingOfferViewModel(true, () => saves++);

        vm.DismissCommand.Execute(null);

        vm.Visible.Should().BeFalse();
        saves.Should().Be(0, "Not now changes nothing");
    }

    [Fact]
    public Task AppHost_StartAndDispose_LeavesNoMarker() => WithHost(lastRunBad: false, cpu: false, (host, dir) =>
    {
        host.RunMarker!.LastRunEndedBadly.Should().BeFalse("nothing ran here before");
        File.Exists(Path.Combine(dir, RunMarker.FileName)).Should().BeTrue("a reset during this run must be noticed next time");
        return Task.CompletedTask;
    }, afterClose: dir => File.Exists(Path.Combine(dir, RunMarker.FileName)).Should().BeFalse("Costas closed properly"));

    [Fact]
    public Task Bar_LastRunEndedBadly_OfferedOnLinuxAndTurnsTheSettingOn() => WithHost(lastRunBad: true, cpu: false, (host, _) =>
    {
        host.RunMarker!.LastRunEndedBadly.Should().BeTrue();
        return InWindow(host, (vm, bar) =>
        {
            bar.IsEffectivelyVisible.Should().Be(OperatingSystem.IsLinux(), "Windows and macOS always draw with the graphics card");
            if (!OperatingSystem.IsLinux()) return;
            vm.DrawingOffer.TurnOnCommand.Execute(null);
            host.Settings.Current.Appearance.DrawWithCpu.Should().BeTrue();
            vm.DrawingOffer.Visible.Should().BeTrue("it says the change takes effect at the next start");
            vm.DrawingOffer.DismissCommand.Execute(null);
            vm.DrawingOffer.Visible.Should().BeFalse();
        });
    });

    [Fact]
    public Task Bar_LastRunClosedProperly_NotOffered() => WithHost(lastRunBad: false, cpu: false, (host, _) =>
        InWindow(host, (_, bar) => bar.IsEffectivelyVisible.Should().BeFalse()));

    [Fact]
    public Task Bar_AlreadyDrawingWithCpu_NotOfferedAgain() => WithHost(lastRunBad: true, cpu: true, (host, _) =>
        InWindow(host, (_, bar) => bar.IsEffectivelyVisible.Should().BeFalse("there is nothing more to offer")));

    private static async Task InWindow(AppHost host, Action<MainViewModel, Border> test)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DrawingOfferTests).Assembly);
        await session.DispatchThenStop(host, () =>
        {
            var vm = new MainViewModel(host);
            var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
            window.Show();
            try
            {
                Settle(window);
                test(vm, window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DrawingOfferBar"));
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private static async Task WithHost(bool lastRunBad, bool cpu, Func<AppHost, string, Task> test, Action<string>? afterClose = null)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-drawoffer-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
        settings.Profile.Callsign = "N0CALL";
        settings.Profile.Grid = "DN40";
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        settings.Appearance.DrawWithCpu = cpu;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        if (lastRunBad) File.WriteAllText(Path.Combine(dir, RunMarker.FileName), "2026-12-24T05:00:00.0000000Z 123\n");
        SqliteDatabase? database = null;
        try
        {
            await using (var host = await AppHost.StartAsync(TestHost.Args(dir)))
            {
                database = host.Database;
                await test(host, dir);
            }
            afterClose?.Invoke(dir);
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

    private static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
