// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia;
using Avalonia.VisualTree;
using Ft8Client.App.Engine;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Core;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Pileups;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;

namespace Ft8Client.App.Tests;

/// <summary>The Following card on Operate (issue #259) and the Follow buttons.</summary>
public class OperateFollowTests
{
    private static readonly DateTime Slot = new(2026, 11, 1, 18, 30, 0, DateTimeKind.Utc);

    public class Recorder : DispatchProxy
    {
        public List<string> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add($"{targetMethod!.Name}({string.Join(",", args ?? [])})");
            return null;
        }
    }

    private static RankedStation Cq(string call) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddSeconds(-3), State = StationState.CallingCq, LastSnr = -10, CqStreak = 1 },
            new NeedResult(NeedTag.NewCountry, 1), new HearsYou(HearsYouKind.None), Chance.Good, true, null);

    private static RankedStation Busy(string call, string partner) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddSeconds(-3), State = StationState.InContact, Partner = partner, LastSnr = -14 },
            new NeedResult(NeedTag.NewCall, 4), new HearsYou(HearsYouKind.None), Chance.Good, false, new WatchReason(WatchReasonKind.InContact, partner));

    private static RankedStation Quiet(string call) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddMinutes(-9), LastHeardEndUtc = Slot.AddMinutes(-9), State = StationState.Quiet, LastSnr = -18 },
            new NeedResult(NeedTag.NewCall, 4), new HearsYou(HearsYouKind.None), Chance.Good, false,
            new WatchReason(WatchReasonKind.WentQuiet, null, Slot.AddMinutes(-9)));

    private static SessionSnapshot Snap(IReadOnlyList<RankedStation> following, IReadOnlyList<string>? marked = null,
                                        IReadOnlyList<string>? quiet = null, IReadOnlyDictionary<string, Pileup>? piles = null,
                                        bool callBusy = false) => new()
    {
        CallBusyStations = callBusy,
        Mode = Mode.Ft8,
        Band = "20m",
        LastDecodedSlot = Slot,
        Rank = new RankResult([Cq("JA1XYZ")], [Busy("K2DEF", "K1ABC")], [], []) { Following = following },
        Followed = following.Select(f => f.Station.Call).ToList(),
        CallWhenFree = marked ?? [],
        FollowedQuiet = quiet ?? [],
        Pileups = piles ?? new Dictionary<string, Pileup>(),
    };

    private static (OperateViewModel Vm, Recorder Commands) Vm()
    {
        var commands = DispatchProxy.Create<IOperateCommands, Recorder>();
        return (new OperateViewModel(commands, () => Slot.AddSeconds(8)), (Recorder)(object)commands);
    }

    [Fact]
    public void Apply_NothingFollowed_CardHidden()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([]), [], 0);

        vm.HasFollowing.Should().BeFalse();
        vm.Following.Should().BeEmpty();
        vm.Line.Select(r => r.Call).Should().Equal("JA1XYZ");
    }

    [Fact]
    public void Apply_Followed_RowsInTheOrderGivenWithTitle()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Busy("ZL2RPA", "K1ABC"), Cq("EA8XX")]), [], 0);

        vm.HasFollowing.Should().BeTrue();
        vm.FollowingTitle.Should().Be("Pinned · 2");
        vm.Following.Select(r => r.Call).Should().Equal("ZL2RPA", "EA8XX");
    }

    [Fact]
    public void Apply_FollowedCqCaller_OffersCallAndSaysWhatItIsDoing()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Cq("EA8XX")]), [], 0);

        var row = vm.Following.Single();
        row.Callable.Should().BeTrue();
        row.ShowCall.Should().BeTrue();
        row.CanMarkFree.Should().BeFalse();
        row.CallText.Should().Be("Call");
        row.Status.Should().Be("Calling CQ, 1 slot");
        row.Db.Should().Be("-10");
    }

    [Fact]
    public void Apply_FollowedBusyStation_OffersCallWhenFreeAndSaysWhoItIsWorking()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Busy("ZL2RPA", "K1ABC")]), [], 0);

        var row = vm.Following.Single();
        row.CanMarkFree.Should().BeTrue();
        row.ShowCall.Should().BeFalse();
        row.CallWhenFreeText.Should().Be("Call when free");
        row.Status.Should().Be("In a contact with K1ABC");
    }

    [Fact]
    public void Apply_FollowedBusyStationWithCallBusyStations_OffersCallAndCallWhenFree()
    {
        var (vm, commands) = Vm();
        vm.Apply(Snap([Busy("ZL2RPA", "K1ABC")], callBusy: true), [], 0);

        var row = vm.Following.Single();
        row.ShowCall.Should().BeTrue();
        row.CanMarkFree.Should().BeTrue();
        row.CallText.Should().Be("Call");
        vm.CallFollowedCommand.Execute(row);
        commands.Calls.Should().Equal("Call(ZL2RPA)");
    }

    [Fact]
    public void Apply_FollowedCqCallerWithCallBusyStations_OffersCallOnly()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Cq("EA8XX")], callBusy: true), [], 0);

        var row = vm.Following.Single();
        row.ShowCall.Should().BeTrue();
        row.CanMarkFree.Should().BeFalse();
    }

    [Fact]
    public void Apply_FollowedBusyStationMarked_SaysSoAndOffersCancel()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Busy("ZL2RPA", "K1ABC")], marked: ["ZL2RPA"]), [], 0);

        var row = vm.Following.Single();
        row.CallWhenFree.Should().BeTrue();
        row.CallWhenFreeText.Should().Be("Cancel");
        row.Status.Should().Be("In a contact with K1ABC · calling when free");
    }

    [Fact]
    public void Apply_FollowedStationQuietPastTheUsualTime_OffersCallNotCallWhenFree()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Quiet("ZL2RPA")], quiet: ["ZL2RPA"]), [], 0);

        var row = vm.Following.Single();
        row.CanMarkFree.Should().BeFalse();
        row.ShowCall.Should().BeTrue();
        row.Status.Should().StartWith("Went quiet");
    }

    [Fact]
    public void Apply_FollowedStationWithCallers_TagsItsRow()
    {
        var (vm, _) = Vm();
        var pile = new Pileup { Target = "EA8XX", CallersSlotUtc = Slot, Callers = [new PileupCaller("W6ABC", Slot, -5, 1400)] };
        vm.Apply(Snap([Cq("EA8XX")], piles: new Dictionary<string, Pileup> { ["EA8XX"] = pile }), [], 0);

        vm.Following.Single().Callers.Should().Be("1 calling");
        vm.Following.Single().HasCallers.Should().BeTrue();
    }

    [Fact]
    public void Apply_FollowedNoLonger_CardHidesAgain()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Cq("EA8XX")]), [], 0);
        vm.Apply(Snap([]), [], 0);

        vm.HasFollowing.Should().BeFalse();
        vm.Following.Should().BeEmpty();
    }

    [Fact]
    public void Commands_FollowUnfollowCallAndMark_SentToTheSession()
    {
        var (vm, commands) = Vm();
        vm.Apply(Snap([Busy("ZL2RPA", "K1ABC"), Cq("EA8XX")], marked: ["ZL2RPA"]), [], 0);

        vm.PinCommand.Execute(vm.Watching.Single().Call);
        vm.PinCommand.Execute(vm.Line.Single().Call);
        vm.UnpinCommand.Execute(vm.Following[1].Call);
        vm.CallFollowedCommand.Execute(vm.Following[1]);
        vm.ToggleFollowedCallWhenFreeCommand.Execute(vm.Following[0]);

        commands.Calls.Should().Equal("Follow(K2DEF,True)", "Follow(JA1XYZ,True)", "Follow(EA8XX,False)", "Call(EA8XX)", "CallWhenFree(ZL2RPA,False)");
    }

    [Fact]
    public void Commands_NullRow_DoNothing()
    {
        var (vm, commands) = Vm();
        vm.PinCommand.Execute(null);
        vm.PinCommand.Execute(" ");
        vm.UnpinCommand.Execute(null);
        vm.CallFollowedCommand.Execute(null);
        vm.ToggleFollowedCallWhenFreeCommand.Execute(null);

        commands.Calls.Should().BeEmpty();
    }

    [Fact]
    public Task OperateView_Followed_CardShowsAboveNextInLineWithItsButtons()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Busy("ZL2RPA", "K1ABC"), Cq("EA8XX")]), [], 0);
        return InWindow(vm, w =>
        {
            var card = w.GetVisualDescendants().OfType<Border>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Pinned");
            card.IsEffectivelyVisible.Should().BeTrue();
            var stack = (StackPanel)card.GetVisualParent()!;
            stack.Children.IndexOf(card).Should().BeLessThan(stack.Children.Count - 3, "it sits above Next in line, Repeats and Watching");
            var texts = card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            texts.Should().Contain(["Pinned · 2", "ZL2RPA", "EA8XX", "In a contact with K1ABC", "Calling CQ, 1 slot"]);
            var buttons = card.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)
                .Select(b => b.Content as string ?? Avalonia.Automation.AutomationProperties.GetName(b)).ToList();
            buttons.Should().Equal("Unpin ZL2RPA", "Call when free", "Unpin EA8XX", "Call");
        });
    }

    [Fact]
    public Task OperateView_NothingFollowed_CardHidden()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([]), [], 0);
        return InWindow(vm, w =>
            w.GetVisualDescendants().OfType<Border>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Pinned")
                .IsEffectivelyVisible.Should().BeFalse());
    }

    [Fact]
    public Task OperateView_EveryCallList_HasAPinOnEachRow()
    {
        var (vm, _) = Vm();
        var snap = Snap([]);
        vm.Apply(snap with { Rank = new RankResult([Cq("JA1XYZ")], [Busy("K2DEF", "K1ABC")], [Cq("W1AW")], []) }, [], 0);
        vm.WatchingOpened = true; // a Watching list of new calls only folds to one line
        return InWindow(vm, w =>
        {
            var pins = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("pin") && b.IsEffectivelyVisible).ToList();
            pins.Select(b => Avalonia.Automation.AutomationProperties.GetName(b)).Should().Equal("Pin JA1XYZ", "Pin W1AW", "Pin K2DEF");
            pins.Select(b => ToolTip.GetTip(b) as string).Should().OnlyContain(tip => tip != null && tip.Contains("Pinning never transmits"));
            w.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).Should().NotContain("Follow");
        });
    }

    [Fact]
    public Task OperateView_PinClicked_PinsThatRowsStation()
    {
        var (vm, commands) = Vm();
        vm.Apply(Snap([]), [], 0);
        return InWindow(vm, w =>
        {
            var pin = w.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Pin JA1XYZ");
            pin.Command!.Execute(pin.CommandParameter);
            commands.Calls.Should().Equal("Follow(JA1XYZ,True)");
        });
    }

    [Fact]
    public void Apply_FollowedQuietStation_ShowsLastHeardAndRefreshKeepsItCurrent()
    {
        var row = new FollowRowViewModel(Quiet("ZL2RPA"), Slot, DistanceUnit.Kilometres);
        row.LastHeard.Should().Be(StationText.Ago(TimeSpan.FromMinutes(9)));
        row.Refresh(Slot.AddMinutes(3));
        row.LastHeard.Should().Be(StationText.Ago(TimeSpan.FromMinutes(12)));
    }

    [Fact]
    public Task OperateView_PinnedRows_UseTheSameColumnsAsNextInLine()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Cq("EA8XX"), Busy("ZL2RPA", "K1ABC")]), [], 0);
        return InWindow(vm, w =>
        {
            var rows = w.GetVisualDescendants().OfType<Grid>()
                .Where(g => Ft8Client.App.Views.ResizableColumns.GetLayout(g) == "Calls" && !Ft8Client.App.Views.ResizableColumns.GetIsHeader(g) && g.IsEffectivelyVisible)
                .ToList();
            var pinned = rows.First(g => g.DataContext is FollowRowViewModel);
            var line = rows.First(g => g.DataContext is StationRowViewModel);
            var x = (Grid g) => g.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value.X;
            x(pinned).Should().BeApproximately(x(line), 0.5, "the Pinned card's rows start where Next in line's do");
            pinned.ColumnDefinitions.Select(c => c.ActualWidth).Should().Equal(line.ColumnDefinitions.Select(c => c.ActualWidth),
                (a, b) => Math.Abs(a - b) < 0.5, "Pinned shares the Next in line columns");
            var headers = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text == "Last heard").ToList();
            headers.Should().HaveCountGreaterThanOrEqualTo(2, "Pinned has its own header row, like Repeats");
        });
    }

    [Fact]
    public Task OperateView_PinnedInPskWithChanceHidden_StatusAndButtonsStillShown()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap([Busy("ZL2RPA", "K1ABC")]) with { Mode = Mode.Psk31 }, [], 0);
        return InWindow(vm, w =>
        {
            var card = w.GetVisualDescendants().OfType<Border>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Pinned");
            card.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => Avalonia.Automation.AutomationProperties.GetName(b))
                .Should().Contain("Unpin ZL2RPA", "the buttons span past the hidden Chance column");
            card.GetVisualDescendants().OfType<TextBlock>().Should().Contain(t => t.IsEffectivelyVisible && t.Text != null && t.Text.Contains("K1ABC"));
        });
    }

    private static Task InWindow(OperateViewModel vm, Action<Window> check)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OperateFollowTests).Assembly);
        return session.Dispatch(() =>
        {
            var window = new Window { Width = 1440, Height = 900, Content = new OperateView { DataContext = vm } };
            window.Show();
            try
            {
                for (var i = 0; i < 3; i++)
                {
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                }
                check(window);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
