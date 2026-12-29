// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Data.Database;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

/// <summary>
/// The red ON AIR bar: clicking it from another view goes back to Operate, and its Halt (Esc) button still only halts.
/// </summary>
public class OnAirBarTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public Task OnAirBar_ClickedOnAnotherView_ShowsOperate(int tab) =>
        RunAsync((vm, window) =>
        {
            vm.Tab = tab;
            OnAir(vm, window);
            var bar = Bar(window);
            bar.Classes.Should().Contain("to-operate", "the bar shows a hand and a Go to Operate tip away from Operate");

            Click(window, BarText(window));

            vm.Tab.Should().Be(0);
            bar.Classes.Should().NotContain("to-operate", "on Operate the bar has nowhere to go");
        });

    [Fact]
    public Task OnAirBar_ClickedOnMeters_ShowsOperate() =>
        RunAsync((vm, window) =>
        {
            vm.Tab = 3;
            vm.HasMeters = true;
            vm.HasPowerOut = true;
            OnAir(vm, window);
            var meters = window.FindControl<StackPanel>("BarMeters")!;
            meters.IsEffectivelyVisible.Should().BeTrue();

            Click(window, meters);

            vm.Tab.Should().Be(0, "the whole bar but its Halt button goes to Operate");
        });

    [Fact]
    public Task OnAirBar_ClickedOnOperate_StaysOnOperate() =>
        RunAsync((vm, window) =>
        {
            vm.Tab = 0;
            OnAir(vm, window);
            Bar(window).Classes.Should().NotContain("to-operate");

            Click(window, BarText(window));

            vm.Tab.Should().Be(0);
        });

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public Task OnAirBar_HaltClicked_HaltsWithoutChangingView(int tab) =>
        RunAsync((vm, window) =>
        {
            vm.Tab = tab;
            OnAir(vm, window);
            var halt = Bar(window).GetVisualDescendants().OfType<Button>().Single();
            halt.Command.Should().BeSameAs(vm.HaltCommand, "Halt (Esc) still halts");
            var clicks = 0;
            halt.Click += (_, _) => clicks++;

            Click(window, halt);

            clicks.Should().Be(1);
            vm.Tab.Should().Be(tab, "Halt only halts; it does not switch views");
        });

    [Fact]
    public Task OnAirGoesToOperate_TabChanges_RaisesPropertyChanged() =>
        // Tab drives the bar's hand cursor and tip, so a change of view must be announced.
        RunAsync((vm, _) =>
        {
            var raised = new List<string?>();
            vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
            vm.Tab = 2;
            vm.OnAirGoesToOperate.Should().BeTrue();
            raised.Should().Contain(nameof(MainViewModel.OnAirGoesToOperate));
            raised.Clear();
            vm.GoToOperate();
            vm.Tab.Should().Be(0);
            vm.OnAirGoesToOperate.Should().BeFalse();
            raised.Should().Contain(nameof(MainViewModel.OnAirGoesToOperate));
        });

    private static Border Bar(Window window) => window.FindControl<Border>("OnAirBar")!;

    private static TextBlock BarText(Window window) =>
        Bar(window).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text?.StartsWith("ON AIR", StringComparison.Ordinal) == true);

    // Shows the bar the way the session does while keyed. The replayed session keeps publishing "not transmitting"
    // (a click runs the dispatcher), so the bar is pinned on: any update that clears Transmitting is put straight back
    // before the next layout or input, whatever the timing.
    private static void OnAir(MainViewModel vm, Window window)
    {
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Transmitting) && !vm.Transmitting && Pinned) vm.Transmitting = true;
        };
        Pinned = true;
        vm.OnAirText = "ON AIR · AB9QT W7LIT R-07";
        vm.Transmitting = true;
        window.UpdateLayout();
        Bar(window).IsEffectivelyVisible.Should().BeTrue();
    }

    // Set on the UI thread only; RunAsync clears it before the window closes.
    [ThreadStatic] private static bool Pinned;

    private static void Click(Window window, Control target)
    {
        var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.UpdateLayout();
        Bar(window).IsEffectivelyVisible.Should().BeTrue("the bar stayed up through the click");
    }

    private static async Task RunAsync(Action<MainViewModel, Window> test)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-onair-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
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
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OnAirBarTests).Assembly);
            await session.DispatchThenStop(host, () =>
            {
                var vm = new MainViewModel(host);
                var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
                window.Show();
                try
                {
                    for (var i = 0; i < 3; i++)
                    {
                        window.UpdateLayout();
                        Dispatcher.UIThread.RunJobs();
                    }
                    test(vm, window);
                }
                finally
                {
                    Pinned = false;
                    vm.Transmitting = false;
                    window.Close();
                }
            }, CancellationToken.None);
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
