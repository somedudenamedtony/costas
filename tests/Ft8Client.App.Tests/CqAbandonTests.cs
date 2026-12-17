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

// While CQ runs with no contact, the contact card's red Abandon (Esc) is enabled and stops the CQ, as it ends a contact
// (owner request 2026-12-17). Stop CQ stays as it was.
public class CqAbandonTests
{
    public class Recorder : DispatchProxy
    {
        public List<string> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add(targetMethod!.Name);
            return null;
        }
    }

    private static readonly ContactView Running =
        new("DL3MIB", "JO31", ContactFlow.CalledCq, ContactOutcome.InProgress, -16, null, [], false, false, string.Empty);

    private static readonly ContactView Logged =
        new("DL3MIB", "JO31", ContactFlow.CalledCq, ContactOutcome.Logged, -16, -12, [], true, false, string.Empty);

    private static SessionSnapshot Snap(Mode mode = Mode.Ft8, bool cq = false, ContactView? contact = null, bool listening = false) =>
        new() { Mode = mode, CallingCq = cq, CqListening = listening, Contact = contact, Rank = new RankResult([], [], [], []) };

    private static (OperateViewModel Vm, Recorder Commands) Build(SessionSnapshot s)
    {
        var commands = DispatchProxy.Create<IOperateCommands, Recorder>();
        var vm = new OperateViewModel(commands, () => DateTime.UtcNow);
        vm.Apply(s, [], 0);
        return (vm, (Recorder)(object)commands);
    }

    [Theory]
    [InlineData(Mode.Ft8)]
    [InlineData(Mode.Ft4)]
    [InlineData(Mode.Psk31)]
    [InlineData(Mode.Rtty)]
    public void Apply_CallingCqNoContact_AbandonStopsCq(Mode mode) =>
        Build(Snap(mode, cq: true)).Vm.AbandonStopsCq.Should().BeTrue();

    [Fact]
    public void Apply_CallingCqAfterContactLogged_AbandonStopsCq() =>
        Build(Snap(cq: true, contact: Logged)).Vm.AbandonStopsCq.Should().BeTrue("the logged contact has nothing left to abandon");

    [Fact]
    public void Apply_CallingCqInContact_StopCqAndAbandonBothOffered()
    {
        var vm = Build(Snap(cq: true, contact: Running)).Vm;

        vm.AbandonStopsCq.Should().BeFalse("Stop CQ finishes this contact, Abandon ends it: they differ");
        vm.CqText.Should().Be("Stop CQ");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Apply_NotCallingCq_CallCqShown(bool listening)
    {
        var vm = Build(Snap(Mode.Psk31, listening: listening)).Vm;

        vm.AbandonStopsCq.Should().BeFalse("PSK's CQ sent / listening has no CQ to stop; Call CQ sends another");
        vm.CqText.Should().Be("Call CQ");
    }

    [Fact]
    public void Apply_CqStopsThenContactStarts_FollowsTheSnapshot()
    {
        var (vm, _) = Build(Snap(cq: true));
        vm.Apply(Snap(cq: true, contact: Running), [], 0);
        vm.AbandonStopsCq.Should().BeFalse();
        vm.Apply(Snap(cq: false), [], 0);
        vm.AbandonStopsCq.Should().BeFalse();
        vm.Apply(Snap(cq: true), [], 0);
        vm.AbandonStopsCq.Should().BeTrue();
    }

    [Fact]
    public void AbandonCommand_CallingCq_AbandonsAndNeverTogglesCq()
    {
        var (vm, commands) = Build(Snap(cq: true));

        vm.AbandonCommand.Execute(null);

        commands.Calls.Should().Equal(nameof(IOperateCommands.Abandon));
    }

    [Theory]
    [InlineData(1600, 1000, false)]
    [InlineData(1100, 700, true)]
    public Task OperateView_CallingCq_RedAbandonEnabled(int width, int height, bool folded) =>
        OnView(width, height, Snap(cq: true), (vm, window) =>
        {
            vm.FoldIdleCard.Should().Be(folded);
            CqButton(window).IsEffectivelyVisible.Should().BeTrue("Stop CQ is unchanged");
            var abandon = AbandonButton(window);
            abandon.IsEffectivelyVisible.Should().BeTrue();
            abandon.IsEffectivelyEnabled.Should().BeTrue();
            if (folded)
            {
                Shown(window, "Log now").Should().BeFalse("the folded line adds only the stop");
                Shown(window, "Resend").Should().BeFalse();
            }
        });

    [Theory]
    [InlineData(1600, 1000)]
    [InlineData(1100, 700)]
    public Task OperateView_InContactCallingCq_StopCqAndAbandonBothShown(int width, int height) =>
        OnView(width, height, Snap(cq: true, contact: Running), (_, window) =>
        {
            CqButton(window).IsEffectivelyVisible.Should().BeTrue();
            AbandonButton(window).IsEffectivelyVisible.Should().BeTrue();
            AbandonButton(window).IsEffectivelyEnabled.Should().BeTrue();
            Shown(window, "Log now").Should().BeTrue();
            Shown(window, "Resend").Should().BeTrue();
        });

    [Theory]
    [InlineData(1600, 1000)]
    [InlineData(1100, 700)]
    public Task OperateView_Idle_CallCqShownAbandonNotAvailable(int width, int height) =>
        OnView(width, height, Snap(), (_, window) =>
        {
            CqButton(window).IsEffectivelyVisible.Should().BeTrue();
            var abandon = AbandonButton(window);
            (abandon.IsEffectivelyVisible && abandon.IsEffectivelyEnabled).Should().BeFalse("there is nothing to abandon");
        });

    [Fact]
    public Task OperateView_CqStopped_CallCqBack() =>
        OnView(1100, 700, Snap(cq: true), (vm, window) =>
        {
            vm.Apply(Snap(), [], 0);
            Settle(window);

            CqButton(window).IsEffectivelyVisible.Should().BeTrue();
            AbandonButton(window).IsEffectivelyVisible.Should().BeFalse("the folded idle line hides the contact's buttons again");
        });

    private static async Task OnView(int width, int height, SessionSnapshot s, Action<OperateViewModel, Window> test)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CqAbandonTests).Assembly);
        await session.Dispatch(() =>
        {
            var (vm, _) = Build(s);
            var window = new Window { Width = width, Height = height, Content = new OperateView { DataContext = vm } };
            window.Show();
            try
            {
                Settle(window);
                test(vm, window);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private static Button CqButton(Window w) => Buttons(w).Single(b => b.Content is "Call CQ" or "Stop CQ");

    private static Button AbandonButton(Window w) => Buttons(w).Single(b => b.Content is "Abandon (Esc)");

    private static bool Shown(Window w, string text) => Buttons(w).Single(b => Equals(b.Content, text)).IsEffectivelyVisible;

    private static IEnumerable<Button> Buttons(Window w) =>
        w.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ContactCard").GetVisualDescendants().OfType<Button>();

    private static void Settle(Window w)
    {
        for (var i = 0; i < 4; i++)
        {
            w.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
