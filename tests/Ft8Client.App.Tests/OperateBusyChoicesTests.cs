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
using Avalonia.VisualTree;
using Ft8Client.App.Engine;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Ranking;

namespace Ft8Client.App.Tests;

/// <summary>
/// Call anyway and Call when free on the contact card when a call stopped because the station was busy (owner request
/// 2026-12-29).
/// </summary>
public class OperateBusyChoicesTests
{
    private static readonly DateTime Slot = new(2026, 12, 29, 18, 30, 0, DateTimeKind.Utc);

    public class Recorder : DispatchProxy
    {
        public List<string> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add($"{targetMethod!.Name}({string.Join(",", args ?? [])})");
            return null;
        }
    }

    private static readonly ContactStep[] Steps =
    [
        new(true, "N8WCR W7LIT DN40", StepState.Done, 1, Slot.AddSeconds(-45)),
        new(false, "W7LIT N8WCR -10", StepState.Upcoming, 0, null),
    ];

    private static ContactView Stopped(ContactOutcome outcome = ContactOutcome.AnsweredOther, ContactFlow flow = ContactFlow.AnswerCq) =>
        new("N8WCR", "EN81", flow, outcome, null, null, Steps, false, false,
            outcome == ContactOutcome.AnsweredOther ? "N8WCR answered K1ABC instead. Stopped calling." : "No reply from N8WCR.")
        {
            OtherCall = outcome == ContactOutcome.AnsweredOther ? "K1ABC" : null,
        };

    private static SessionSnapshot Snap(ContactView? contact, IReadOnlyList<string>? marked = null, IReadOnlyList<string>? pinned = null) => new()
    {
        Mode = Mode.Ft8,
        Band = "20m",
        LastDecodedSlot = Slot,
        Contact = contact,
        Rank = new RankResult([], [], [], []),
        CallWhenFree = marked ?? [],
        Followed = pinned ?? [],
    };

    private static (OperateViewModel Vm, Recorder Commands) Vm()
    {
        var commands = DispatchProxy.Create<IOperateCommands, Recorder>();
        return (new OperateViewModel(commands, () => Slot.AddSeconds(8)), (Recorder)(object)commands);
    }

    [Fact]
    public void Apply_StoppedBecauseBusy_OffersBothChoices()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped()), [], 0);

        vm.Panel.ShowBusyChoices.Should().BeTrue();
        vm.Panel.WhenFreeSet.Should().BeFalse();
        vm.Panel.Subline.Should().Be("N8WCR answered K1ABC instead. Stopped calling.");
    }

    [Theory]
    [InlineData(ContactOutcome.InProgress)]
    [InlineData(ContactOutcome.NoReply)]
    [InlineData(ContactOutcome.Abandoned)]
    [InlineData(ContactOutcome.Logged)]
    [InlineData(ContactOutcome.Watchdog)]
    public void Apply_OtherOutcome_NoBusyChoices(ContactOutcome outcome)
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped(outcome)), [], 0);

        vm.Panel.ShowBusyChoices.Should().BeFalse();
    }

    [Fact]
    public void Apply_NoContact_NoBusyChoices()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(null), [], 0);

        vm.Panel.ShowBusyChoices.Should().BeFalse();
    }

    [Fact]
    public void Apply_MarkedAndPinned_SaysSoInPlaceOfTheButton()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped(), marked: ["N8WCR"], pinned: ["N8WCR"]), [], 0);

        vm.Panel.ShowBusyChoices.Should().BeTrue();
        vm.Panel.WhenFreeSet.Should().BeTrue();
        vm.Panel.WhenFreeText.Should().Be("Calling N8WCR when it is free · Pinned");
    }

    [Fact]
    public void Apply_MarkedButPinListFull_SaysOnlyWhenFree()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped(), marked: ["N8WCR"]), [], 0);

        vm.Panel.WhenFreeText.Should().Be("Calling N8WCR when it is free");
    }

    [Fact]
    public void Apply_AnotherStationMarked_StillOffersCallWhenFree()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped(), marked: ["K2DEF"]), [], 0);

        vm.Panel.WhenFreeSet.Should().BeFalse();
    }

    [Fact]
    public void CallBusyAnyway_StoppedBecauseBusy_CallsAnyway()
    {
        var (vm, commands) = Vm();
        vm.Apply(Snap(Stopped()), [], 0);

        vm.CallBusyAnywayCommand.Execute(null);

        commands.Calls.Should().Equal("CallAnyway(N8WCR)");
    }

    [Fact]
    public void CallBusyWhenFree_StoppedBecauseBusy_MarksAndPins()
    {
        var (vm, commands) = Vm();
        vm.Apply(Snap(Stopped()), [], 0);

        vm.CallBusyWhenFreeCommand.Execute(null);

        commands.Calls.Should().Equal("CallWhenFreeAndPin(N8WCR)");
    }

    [Fact]
    public void CallBusyWhenFree_AlreadyMarked_DoesNothing()
    {
        var (vm, commands) = Vm();
        vm.Apply(Snap(Stopped(), marked: ["N8WCR"]), [], 0);

        vm.CallBusyWhenFreeCommand.Execute(null);

        commands.Calls.Should().BeEmpty();
    }

    [Fact]
    public void BusyCommands_NoBusyContact_DoNothing()
    {
        var (vm, commands) = Vm();
        vm.Apply(Snap(Stopped(ContactOutcome.NoReply)), [], 0);

        vm.CallBusyAnywayCommand.Execute(null);
        vm.CallBusyWhenFreeCommand.Execute(null);

        commands.Calls.Should().BeEmpty();
    }

    [Fact]
    public Task OperateView_StoppedBecauseBusy_ShowsBothButtonsUnderTheReason()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped()), [], 0);
        return InWindow(vm, w =>
        {
            Visible(w, "CallAnywayButton").Should().BeTrue();
            Visible(w, "CallWhenFreeButton").Should().BeTrue();
            Visible(w, "WhenFreeNote").Should().BeFalse();
            var anyway = w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CallAnywayButton");
            anyway.Content.Should().Be("Call anyway");
            anyway.Command.Should().BeSameAs(vm.CallBusyAnywayCommand);
        });
    }

    [Fact]
    public Task OperateView_Marked_ShowsTheNoteInPlaceOfCallWhenFree()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped(), marked: ["N8WCR"], pinned: ["N8WCR"]), [], 0);
        return InWindow(vm, w =>
        {
            Visible(w, "CallAnywayButton").Should().BeTrue();
            Visible(w, "CallWhenFreeButton").Should().BeFalse();
            Visible(w, "WhenFreeNote").Should().BeTrue();
        });
    }

    [Fact]
    public Task OperateView_OtherOutcome_HidesTheButtons()
    {
        var (vm, _) = Vm();
        vm.Apply(Snap(Stopped(ContactOutcome.NoReply)), [], 0);
        return InWindow(vm, w =>
        {
            Visible(w, "CallAnywayButton").Should().BeFalse();
            Visible(w, "CallWhenFreeButton").Should().BeFalse();
        });
    }

    private static bool Visible(Window w, string name) =>
        w.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name).IsEffectivelyVisible;

    private static Task InWindow(OperateViewModel vm, Action<Window> check)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OperateBusyChoicesTests).Assembly);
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
