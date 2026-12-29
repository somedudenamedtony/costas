// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using System.Reflection;
using Ft8Client.App.Engine;
using Ft8Client.App.ViewModels;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Messages;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;
using Ft8Client.Core.Time;

namespace Ft8Client.App.Tests;

/// <summary>Call next (owner request 2026-12-29): during a contact, Call on Next in line or Repeats queues the station.</summary>
public class OperateCallNextTests
{
    private static readonly DateTime Slot = new(2026, 12, 29, 18, 30, 0, DateTimeKind.Utc);

    public class Recorder : DispatchProxy
    {
        public List<string> Calls { get; } = [];

        public List<(string Call, bool On)> Next { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IOperateCommands.Call)) Calls.Add((string)args![0]!);
            if (targetMethod?.Name == nameof(IOperateCommands.CallNext)) Next.Add(((string)args![0]!, (bool)args[1]!));
            return null;
        }
    }

    private static RankedStation Cq(string call, StationState state = StationState.CallingCq) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddSeconds(-15), State = state, LastSnr = -8 },
            new NeedResult(NeedTag.NewCall, 4), new HearsYou(HearsYouKind.None), Chance.Good, true, null);

    private static ContactView Working(string call, ContactOutcome outcome = ContactOutcome.InProgress, bool held = false) =>
        new(call, "FN42", ContactFlow.CalledCq, outcome, null, null, [], false, false, string.Empty) { Held = held };

    private static (OperateViewModel Vm, Recorder Commands) Build(SessionSnapshot s)
    {
        var commands = DispatchProxy.Create<IOperateCommands, Recorder>();
        var vm = new OperateViewModel(commands, () => Slot.AddSeconds(6));
        vm.Apply(s, [], 0);
        return (vm, (Recorder)(object)commands);
    }

    private static SessionSnapshot Snap(ContactView? contact, IReadOnlyList<RankedStation> line, IReadOnlyList<RankedStation>? worked = null,
                                        IReadOnlyList<string>? marked = null, IReadOnlyList<WaitingCaller>? waiting = null, Mode mode = Mode.Ft8) =>
        new()
        {
            Mode = mode, Contact = contact, Rank = new RankResult(line, [], worked ?? [], []), CallWhenFree = marked ?? [], Waiting = waiting ?? [],
        };

    [Fact]
    public void Apply_NotInContact_NoQueueAndCallCallsAtOnce()
    {
        var (vm, commands) = Build(Snap(null, [Cq("JA1AAA")]));
        vm.QueueShown.Should().BeFalse();
        vm.Line[0].CallText.Should().Be("Call");
        vm.Line[0].ShowQueue.Should().BeFalse();

        vm.CallRowCommand.Execute(vm.Line[0]);
        vm.QueueRowCommand.Execute(vm.Line[0]);
        commands.Calls.Should().Equal("JA1AAA");
        commands.Next.Should().BeEmpty("Queue does nothing while it is hidden");
    }

    [Fact]
    public void QueueRow_InContact_QueuesWithoutCalling()
    {
        var (vm, commands) = Build(Snap(Working("K1ABC"), [Cq("JA1AAA")]));
        vm.QueueShown.Should().BeTrue();
        vm.Line[0].ShowQueue.Should().BeTrue();
        vm.Line[0].QueueText.Should().Be("Queue");
        vm.Line[0].QueueTip.Should().Contain("JA1AAA").And.Contain("carries on");

        vm.QueueRowCommand.Execute(vm.Line[0]);
        commands.Next.Should().Equal(("JA1AAA", true));
        commands.Calls.Should().BeEmpty("the contact in progress is left alone");
    }

    [Fact]
    public void CallRow_InContact_StillCallsAtOnce()
    {
        var (vm, commands) = Build(Snap(Working("K1ABC"), [Cq("JA1AAA")]));
        vm.Line[0].CallText.Should().Be("Call");

        vm.CallRowCommand.Execute(vm.Line[0]);
        commands.Calls.Should().Equal("JA1AAA");
        commands.Next.Should().BeEmpty();
    }

    [Fact]
    public void QueueRow_Queued_TakesItOffTheQueue()
    {
        var (vm, commands) = Build(Snap(Working("K1ABC"), [Cq("JA1AAA")], marked: ["JA1AAA"]));
        vm.Line[0].QueueText.Should().Be("Queued");
        vm.Line[0].Queued.Should().BeTrue();
        vm.Line[0].QueueTip.Should().Contain("take it off");

        vm.QueueRowCommand.Execute(vm.Line[0]);
        commands.Next.Should().Equal(("JA1AAA", false));
        commands.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Apply_InContact_StationCallingMeQueuesWithAnswerTip()
    {
        var (vm, commands) = Build(Snap(Working("K1ABC"), [Cq("JA1AAA", StationState.CallingMe)]));
        vm.Line[0].CallText.Should().Be("Answer");
        vm.Line[0].QueueText.Should().Be("Queue");
        vm.Line[0].QueueTip.Should().StartWith("Answer JA1AAA when this contact is over");

        vm.QueueRowCommand.Execute(vm.Line[0]);
        commands.Next.Should().Equal(("JA1AAA", true));
    }

    [Fact]
    public void Apply_InContact_CallerMarkedAnswerAfterReadsQueued()
    {
        var waiting = new WaitingCaller("JA1AAA", "PM95", -9, MessageKind.GridReply, null, SlotParity.Even, 1200, Slot, Slot, AnswerAfter: true);
        var (vm, _) = Build(Snap(Working("K1ABC"), [Cq("JA1AAA", StationState.CallingMe)], waiting: [waiting]));
        vm.Line[0].QueueText.Should().Be("Queued");
    }

    [Fact]
    public void Apply_StationInContactListed_HiddenAndOthersOfferQueue()
    {
        var (vm, _) = Build(Snap(Working("JA1AAA"), [Cq("JA1AAA"), Cq("VK3XYZ")]));
        vm.Line.Select(r => r.Call).Should().Equal("VK3XYZ");
        vm.Line[0].ShowQueue.Should().BeTrue();
    }

    [Fact]
    public void Apply_ContactFinished_QueueButtonsGo()
    {
        var (vm, _) = Build(Snap(Working("K1ABC"), [Cq("JA1AAA")], marked: ["JA1AAA"]));
        vm.Line[0].QueueText.Should().Be("Queued");

        vm.Apply(Snap(Working("K1ABC", ContactOutcome.Logged), [Cq("JA1AAA")], marked: ["JA1AAA"]), [], 0);
        vm.QueueShown.Should().BeFalse();
        vm.Line[0].ShowQueue.Should().BeFalse();
        vm.Line[0].Queued.Should().BeFalse("Queued shows only during a contact");
    }

    [Fact]
    public void Apply_ContactHeldAfterFirstEsc_NoQueue()
    {
        var (vm, _) = Build(Snap(Working("K1ABC", held: true), [Cq("JA1AAA")]));
        vm.QueueShown.Should().BeFalse();
        vm.Line[0].ShowQueue.Should().BeFalse();
    }

    [Fact]
    public void Apply_KeyboardMode_NoQueueInContact()
    {
        var (vm, _) = Build(Snap(Working("K1ABC"), [Cq("JA1AAA")], mode: Mode.Psk31));
        vm.QueueShown.Should().BeFalse();
        vm.Line[0].ShowQueue.Should().BeFalse();
    }

    [Fact]
    public void QueueRepeat_InContact_QueuesAndQueuedTakesOff()
    {
        var (vm, commands) = Build(Snap(Working("K1ABC"), [], worked: [Cq("JA1AAA")]));
        vm.Repeats[0].CallText.Should().Be("Call");
        vm.Repeats[0].QueueText.Should().Be("Queue");
        vm.QueueRepeatCommand.Execute(vm.Repeats[0]);
        commands.Next.Should().Equal(("JA1AAA", true));

        vm.Apply(Snap(Working("K1ABC"), [], worked: [Cq("JA1AAA")], marked: ["JA1AAA"]), [], 0);
        vm.Repeats[0].QueueText.Should().Be("Queued");
        vm.QueueRepeatCommand.Execute(vm.Repeats[0]);
        commands.Next.Should().Equal(("JA1AAA", true), ("JA1AAA", false));
        commands.Calls.Should().BeEmpty();

        vm.CallRepeatCommand.Execute(vm.Repeats[0]);
        commands.Calls.Should().Equal(["JA1AAA"], "Call on a repeat still calls at once");
    }

    [Theory]
    [InlineData(false, "Queue")]
    [InlineData(true, "Queued")]
    public void Text_States_ReadsAsExpected(bool queued, string expected) =>
        CallNextButton.Text(queued).Should().Be(expected);
}
