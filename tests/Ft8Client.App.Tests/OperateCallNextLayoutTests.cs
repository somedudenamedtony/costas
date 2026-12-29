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

/// <summary>Call next (owner request 2026-12-29): the Queue and Queued buttons fit the Call column.</summary>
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
    public async Task OperateView_InContact_CallNextButtonsFitTheCallColumn(int width)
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
                var buttons = list.GetVisualDescendants().OfType<Button>()
                    .Where(b => AutomationProperties.GetName(b) is { } n && n.StartsWith("Call or answer", StringComparison.Ordinal)).ToList();
                buttons.Select(b => b.Content).Should().Equal("Queue", "Queue", "Queued", "Queue");
                var pins = list.GetVisualDescendants().OfType<Button>()
                    .Where(b => AutomationProperties.GetName(b) is { } n && n.StartsWith("Pin ", StringComparison.Ordinal)).ToList();
                pins.Should().HaveCount(4);
                for (var i = 0; i < buttons.Count; i++)
                {
                    var b = buttons[i];
                    var right = b.TranslatePoint(new Point(b.Bounds.Width, 0), list)!.Value.X;
                    right.Should().BeLessThanOrEqualTo(list.Viewport.Width + 0.5, $"{b.Content} is not cut off at {width} px");
                    var pinRight = pins[i].TranslatePoint(new Point(pins[i].Bounds.Width, 0), list)!.Value.X;
                    var callLeft = b.TranslatePoint(new Point(0, 0), list)!.Value.X;
                    pinRight.Should().BeLessThanOrEqualTo(callLeft - 10 + 0.5, $"the pin sits clear of {b.Content} at {width} px");
                    var cell = pins[i].FindAncestorOfType<StackPanel>()!;
                    var row = (Grid)cell.Parent!;
                    var columnLeft = row.TranslatePoint(new Point(row.ColumnDefinitions.Take(11).Sum(c => c.ActualWidth), 0), list)!.Value.X;
                    cell.TranslatePoint(new Point(0, 0), list)!.Value.X.Should().BeGreaterThanOrEqualTo(columnLeft - 0.5,
                        $"pin and {b.Content} stay inside the Call column at {width} px");
                }
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
