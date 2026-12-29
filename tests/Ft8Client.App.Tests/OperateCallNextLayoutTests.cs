// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ft8Client.App.Engine;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;

namespace Ft8Client.App.Tests;

/// <summary>Call next (owner request 2026-12-29): Queue beside Call fits the Call column.</summary>
public class OperateCallNextLayoutTests
{
    private static readonly DateTime Slot = new(2026, 12, 29, 19, 16, 0, DateTimeKind.Utc);

    public class NoCommands : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
    }

    private static RankedStation Cq(string call, StationState state = StationState.CallingCq) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddSeconds(-3), State = state, LastSnr = -10 },
            new NeedResult(NeedTag.NewCall, 4), new HearsYou(HearsYouKind.None), Chance.Good, true, null);

    [Theory]
    [InlineData(1100)]
    [InlineData(1280)]
    [InlineData(1366)]
    [InlineData(1920)]
    public async Task OperateView_InContact_QueueBesideCallFitsTheCallColumn(int width)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OperateCallNextLayoutTests).Assembly);
        await session.Dispatch(() =>
        {
            var vm = new OperateViewModel(DispatchProxy.Create<IOperateCommands, NoCommands>(), () => Slot.AddSeconds(8));
            vm.Apply(new SessionSnapshot
            {
                Mode = Mode.Ft8,
                LastDecodedSlot = Slot,
                Contact = new ContactView("K1ABC", "FN42", ContactFlow.CalledCq, ContactOutcome.InProgress, -10, null, [], false, false, string.Empty),
                Rank = new RankResult([Cq("VK3XYZ"), Cq("JA1ABC", StationState.CallingMe), Cq("ZL2RPA")], [], [Cq("W1AW")], []),
                CallWhenFree = ["ZL2RPA"],
            }, [], 0);
            var window = new Window { Width = width, Height = 720, Content = new OperateView { DataContext = vm } };
            window.Show();
            try
            {
                for (var i = 0; i < 3; i++)
                {
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                }
                var list = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "LeftScroll");
                var named = list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
                List<Button> Named(string prefix) => [.. named.Where(b => AutomationProperties.GetName(b) is { } n && n.StartsWith(prefix, StringComparison.Ordinal))];
                var calls = Named("Call or answer");
                var queues = Named("Queue ");
                var pins = Named("Pin ");
                calls.Select(b => b.Content).Should().Equal("Call", "Answer", "Call", "Call");
                queues.Select(b => b.Content).Should().Equal("Queue", "Queue", "Queued", "Queue");
                pins.Should().HaveCount(4);
                for (var i = 0; i < calls.Count; i++)
                {
                    double Left(Control c) => c.TranslatePoint(new Point(0, 0), list)!.Value.X;
                    double Right(Control c) => c.TranslatePoint(new Point(c.Bounds.Width, 0), list)!.Value.X;
                    Right(queues[i]).Should().BeLessThanOrEqualTo(list.Viewport.Width + 0.5, $"{queues[i].Content} is not cut off at {width} px");
                    Right(calls[i]).Should().BeLessThanOrEqualTo(Left(queues[i]) - 10 + 0.5, $"Queue sits right of {calls[i].Content} with a gap at {width} px");
                    Right(pins[i]).Should().BeLessThanOrEqualTo(Left(calls[i]) - 10 + 0.5, $"the pin sits clear of {calls[i].Content} at {width} px");
                    var cell = pins[i].FindAncestorOfType<StackPanel>()!;
                    var row = (Grid)cell.Parent!;
                    var columnLeft = row.TranslatePoint(new Point(row.ColumnDefinitions.Take(11).Sum(c => c.ActualWidth), 0), list)!.Value.X;
                    Left(cell).Should().BeGreaterThanOrEqualTo(columnLeft - 0.5, $"pin, {calls[i].Content} and Queue stay inside the Call column at {width} px");
                }

                // The header's Call column widens with the rows, so the columns still line up.
                var header = list.GetVisualDescendants().OfType<Grid>().First(g => ResizableColumns.GetLayout(g) == "Calls" && ResizableColumns.GetIsHeader(g));
                header.ColumnDefinitions[11].Width.Value.Should().Be(((Grid)pins[0].FindAncestorOfType<StackPanel>()!.Parent!).ColumnDefinitions[11].Width.Value).And.Be(106 + OperateView.QueueWidth);

                // Last heard is the last column to go (owner decision): it still shows beside both buttons, a laptop included.
                header.ColumnDefinitions[6].Width.Value.Should().BeGreaterThan(0, $"Last heard still shows at {width} px");

                // Once the contact is over the Queue buttons go and the column is as before.
                vm.Apply(new SessionSnapshot { Mode = Mode.Ft8, LastDecodedSlot = Slot, Rank = new RankResult([Cq("VK3XYZ")], [], [], []) }, [], 0);
                for (var i = 0; i < 3; i++)
                {
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                }
                header.ColumnDefinitions[11].Width.Value.Should().Be(106);
                list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => AutomationProperties.GetName(b) ?? string.Empty)
                    .Should().NotContain(n => n.StartsWith("Queue ", StringComparison.Ordinal));
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    // A queued station is pinned (owner request 2026-12-29): the Pinned row's unpin pin, Call and Queue fit beside its status.
    [Theory]
    [InlineData(1100)]
    [InlineData(1280)]
    [InlineData(1920)]
    public async Task OperateView_InContact_PinnedRowQueueFits(int width)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OperateCallNextLayoutTests).Assembly);
        await session.Dispatch(() =>
        {
            var vm = new OperateViewModel(DispatchProxy.Create<IOperateCommands, NoCommands>(), () => Slot.AddSeconds(8));
            vm.Apply(new SessionSnapshot
            {
                Mode = Mode.Ft8,
                LastDecodedSlot = Slot,
                Contact = new ContactView("K1ABC", "FN42", ContactFlow.CalledCq, ContactOutcome.InProgress, -10, null, [], false, false, string.Empty),
                Rank = new RankResult([Cq("VK3XYZ")], [], [], []) { Following = [Cq("ZL2RPA"), Cq("JA1ABC", StationState.CallingMe)] },
                Followed = ["ZL2RPA", "JA1ABC"],
                CallWhenFree = ["ZL2RPA"],
            }, [], 0);
            var window = new Window { Width = width, Height = 720, Content = new OperateView { DataContext = vm } };
            window.Show();
            try
            {
                for (var i = 0; i < 3; i++)
                {
                    window.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                }
                var list = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "LeftScroll");
                var named = list.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
                List<Button> Named(string prefix) => [.. named.Where(b => AutomationProperties.GetName(b) is { } n && n.StartsWith(prefix, StringComparison.Ordinal))];
                var unpins = Named("Unpin ");
                unpins.Should().HaveCount(2);
                foreach (var unpin in unpins)
                {
                    var cell = unpin.FindAncestorOfType<StackPanel>()!;
                    var buttons = cell.Children.OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
                    buttons.Select(b => b.Content as string ?? "pin").Should().Equal(
                        unpin == unpins[0] ? ["pin", "Call", "Queued"] : ["pin", "Answer", "Queue"]);
                    double Left(Control c) => c.TranslatePoint(new Point(0, 0), list)!.Value.X;
                    double Right(Control c) => c.TranslatePoint(new Point(c.Bounds.Width, 0), list)!.Value.X;
                    Right(buttons[^1]).Should().BeLessThanOrEqualTo(list.Viewport.Width + 0.5, $"Queue is not cut off at {width} px");
                    for (var b = 1; b < buttons.Count; b++)
                        Right(buttons[b - 1]).Should().BeLessThanOrEqualTo(Left(buttons[b]) - 10 + 0.5, $"buttons do not overlap at {width} px");
                    var status = ((Grid)cell.Parent!).Children.OfType<TextBlock>().First();
                    Right(status).Should().BeLessThanOrEqualTo(Left(cell) + 0.5, $"the status stops short of the buttons at {width} px");
                }
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
