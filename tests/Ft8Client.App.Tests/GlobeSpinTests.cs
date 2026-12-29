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
using FluentAssertions;
using Ft8Client.App.Views;

namespace Ft8Client.App.Tests;

public class GlobeSpinTests
{
    private static readonly DateTime T0 = new(2026, 12, 24, 16, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ShouldTurn_JustStartedInUse_Turns() =>
        new GlobeSpin(T0).ShouldTurn(free: true, windowShown: true, T0).Should().BeTrue();

    [Fact]
    public void ShouldTurn_NotFree_Rests() =>
        new GlobeSpin(T0).ShouldTurn(free: false, windowShown: true, T0).Should().BeFalse();

    [Fact]
    public void ShouldTurn_WindowMinimized_Rests() =>
        new GlobeSpin(T0).ShouldTurn(free: true, windowShown: false, T0).Should().BeFalse();

    [Fact]
    public void ShouldTurn_JustUnderRestAfter_StillTurns() =>
        new GlobeSpin(T0).ShouldTurn(true, true, T0 + GlobeSpin.RestAfter - TimeSpan.FromSeconds(1)).Should().BeTrue();

    [Fact]
    public void ShouldTurn_IdleForRestAfter_Rests() =>
        new GlobeSpin(T0).ShouldTurn(true, true, T0 + GlobeSpin.RestAfter).Should().BeFalse();

    [Fact]
    public void Activity_AfterResting_TurnsAgainForAnotherRestAfter()
    {
        var spin = new GlobeSpin(T0);
        var later = T0 + TimeSpan.FromMinutes(10);
        spin.ShouldTurn(true, true, later).Should().BeFalse();

        spin.Activity(later);

        spin.ShouldTurn(true, true, later).Should().BeTrue();
        spin.ShouldTurn(true, true, later + GlobeSpin.RestAfter).Should().BeFalse();
    }

    [Fact]
    public void Activity_OlderTime_DoesNotShortenTheTurn()
    {
        var spin = new GlobeSpin(T0 + TimeSpan.FromMinutes(1));

        spin.Activity(T0);

        spin.ShouldTurn(true, true, T0 + GlobeSpin.RestAfter + TimeSpan.FromSeconds(30)).Should().BeTrue();
    }

    [Fact]
    public void IntervalFor_TurningAndResting_KeepsTheLookAndSlowsTheRest()
    {
        GlobeSpin.IntervalFor(true).Should().Be(TimeSpan.FromMilliseconds(50), "the globe turns exactly as before");
        GlobeSpin.IntervalFor(false).Should().BeGreaterThan(GlobeSpin.IntervalFor(true));
    }

    [Fact]
    public async Task StationMap_InWindow_TurnsThenRestsWhenIdleAndWakesOnActivity()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GlobeSpinTests).Assembly);
        await session.Dispatch(() =>
        {
            var clock = new SettableTime(T0);
            var map = new StationMap { World = true, Width = 300, Height = 300, Time = clock };
            var window = new Window { Content = map, Width = 400, Height = 400 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var before = map.Longitude;
                map.TickForTests();
                map.Longitude.Should().NotBe(before, "a globe in use turns");
                map.SpinInterval.Should().Be(GlobeSpin.TurnInterval);

                clock.Now = T0 + GlobeSpin.RestAfter + TimeSpan.FromSeconds(1);
                var resting = map.Longitude;
                map.TickForTests();
                map.Longitude.Should().Be(resting, "nobody used the window for the rest time");
                map.SpinInterval.Should().Be(GlobeSpin.RestInterval);

                window.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.A });
                map.SpinInterval.Should().Be(GlobeSpin.TurnInterval, "activity brings the turn back at once");
                map.TickForTests();
                map.Longitude.Should().NotBe(resting);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public void IntervalFor_Calm_FourRedrawsASecondAndTheSameRest()
    {
        GlobeSpin.IntervalFor(true, calm: true).Should().Be(TimeSpan.FromMilliseconds(200));
        GlobeSpin.IntervalFor(false, calm: true).Should().Be(GlobeSpin.RestInterval);
        GlobeSpin.IntervalFor(true, calm: false).Should().Be(GlobeSpin.TurnInterval);
    }

    [Fact]
    public void StepDegrees_CalmOrNot_SameSpeed()
    {
        GlobeSpin.StepDegrees(false).Should().Be(0.3, "the globe turns exactly as before");
        var normal = GlobeSpin.StepDegrees(false) / GlobeSpin.TurnInterval.TotalSeconds;
        var calm = GlobeSpin.StepDegrees(true) / GlobeSpin.CalmTurnInterval.TotalSeconds;
        calm.Should().BeApproximately(normal, 1e-9, "fewer, larger steps keep the globe's speed");
    }

    [Fact]
    public async Task StationMap_Calm_TurnsInLargerStepsLessOftenAndWakesCalm()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GlobeSpinTests).Assembly);
        await session.Dispatch(() =>
        {
            var clock = new SettableTime(T0);
            var map = new StationMap { World = true, Width = 300, Height = 300, Time = clock, Calm = true };
            var window = new Window { Content = map, Width = 400, Height = 400 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var before = map.Longitude;
                map.TickForTests();
                map.Longitude.Should().BeApproximately((before + GlobeSpin.StepDegrees(true)) % 360, 1e-9);
                map.SpinInterval.Should().Be(GlobeSpin.CalmTurnInterval);

                clock.Now = T0 + GlobeSpin.RestAfter + TimeSpan.FromSeconds(1);
                map.TickForTests();
                map.SpinInterval.Should().Be(GlobeSpin.RestInterval, "it still rests when idle");

                window.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.A });
                map.SpinInterval.Should().Be(GlobeSpin.CalmTurnInterval, "waking keeps the calm pace");
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StationMap_WindowMinimized_Rests()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GlobeSpinTests).Assembly);
        await session.Dispatch(() =>
        {
            var map = new StationMap { World = true, Width = 300, Height = 300, Time = new SettableTime(T0) };
            var window = new Window { Content = map, Width = 400, Height = 400 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                map.ShouldTurn().Should().BeTrue();
                window.WindowState = WindowState.Minimized;
                Dispatcher.UIThread.RunJobs();
                map.ShouldTurn().Should().BeFalse();
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task StationMap_FlatMap_NeverTurns()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(GlobeSpinTests).Assembly);
        await session.Dispatch(() =>
        {
            var map = new StationMap { World = false, Width = 300, Height = 300, Time = new SettableTime(T0) };
            var window = new Window { Content = map, Width = 400, Height = 400 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                map.ShouldTurn().Should().BeFalse();
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private sealed class SettableTime(DateTime start) : TimeProvider
    {
        public DateTime Now { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }
}
