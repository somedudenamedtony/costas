// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Core;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Time;
using Ft8Client.Data.Reference;

namespace Ft8Client.App.Tests;

/// <summary>Clicking an award card on the Awards view shows that award on the right, with its Show menu filled in.</summary>
public sealed class AwardsViewSelectionTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 10, 12, 18, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ft8awv-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task CardClick_Was_RightSideShowsWasWithItsShowChoice()
    {
        Directory.CreateDirectory(_dir);
        var history = new HeardHistoryService(_dir, ReferenceData.LoadCountries(), new ManualClock(Now));
        await history.Refresh();
        var log = LogIndex.Build([new LogContact("K1ABC", "20m", "FT8", "FN42", "K", "MA", true, Now)]);
        var vm = new AwardsViewModel(() => log, ReferenceData.LoadCountries(), history, () => Now, a => a()) { SelectedMode = ModeGroups.AllModes };

        // Dispatch directly: Avalonia.Headless.XUnit 12.1.3's discoverer targets an older xUnit API.
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AwardsViewSelectionTests).Assembly);
        await session.Dispatch(() => Check(vm), CancellationToken.None);
    }

    private static void Check(AwardsViewModel vm)
    {
        vm.Refresh();
        var window = new Window { Width = 1280, Height = 900, Content = new AwardsView { DataContext = vm } };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var cards = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("award-card")).ToList();
            cards.Should().HaveCount(4);
            var was = cards.Single(b => b.DataContext is AwardCardViewModel { Title: "WAS" });

            was.Command!.Execute(was.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            vm.DetailTitle.Should().Be("WAS");
            var show = window.GetVisualDescendants().OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "Show");
            show.IsEffectivelyVisible.Should().BeTrue();
            show.SelectedItem.Should().Be(AwardsViewModel.ShowNeeded, "the menu shows its choice, not an empty box");
            show.ItemCount.Should().Be(4);
            window.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("selected")).Should().Be(1);

            // VUCC offers different choices; the menu still shows the first of them.
            var vucc = cards.Single(b => b.DataContext is AwardCardViewModel { Title: "VUCC" });
            vucc.Command!.Execute(vucc.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            show.ItemCount.Should().Be(3);
            show.SelectedItem.Should().Be(AwardsViewModel.ShowUnconfirmed);

            cards[0].Command!.Execute(cards[0].CommandParameter);
            Dispatcher.UIThread.RunJobs();
            show.IsEffectivelyVisible.Should().BeFalse("DXCC has the band choice instead");
        }
        finally
        {
            window.Close();
        }
    }
}
