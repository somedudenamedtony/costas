// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Data.Database;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

public class SettingsWindowTests
{
    [Fact]
    public void Matches_EveryWordSomewhere_True()
    {
        var e = new SettingsSearchEntry("Sync", "Logbooks", ["Read my logbook and upload new contacts", "minutes"], Page: null!, null);
        e.Matches("upload logbooks").Should().BeTrue("one word is in the text, the other is the page");
        e.Matches("UPLOAD").Should().BeTrue();
        e.Matches("upload tqsl").Should().BeFalse();
    }

    [Fact]
    public void Display_LabelDoesNotMatch_ShowsTheMatchingLine()
    {
        var e = new SettingsSearchEntry("Sync", "Logbooks", ["Read my logbook and upload new contacts", "minutes"], Page: null!, null);
        e.Display("upload").Should().Be("Read my logbook and upload new contacts");
        e.Display("sync").Should().Be("Sync");
    }

    [Fact]
    public async Task SettingsWindow_SidebarAndSearch_ReachEveryPageAndOpenLogbookSections()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-settings-" + Guid.NewGuid());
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
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SettingsWindowTests).Assembly);
            await session.DispatchThenStop(host, () =>
            {
                var vm = new SettingsViewModel(host);
                var window = new SettingsWindow { DataContext = vm };
                window.Show();
                try
                {
                    var pages = window.FindControl<TabControl>("Pages")!;
                    var nav = window.FindControl<StackPanel>("Nav")!;
                    var search = window.FindControl<TextBox>("Search")!;
                    var headers = pages.Items.OfType<TabItem>().Select(t => (string)t.Header!).ToList();

                    // The page numbers the view model jumps to name the right pages.
                    headers[SettingsViewModel.ContactsPage].Should().Be("Contacts");
                    headers[SettingsViewModel.KeyboardPage].Should().Be("PSK and RTTY");
                    headers[SettingsViewModel.WhoToCallPage].Should().Be("Who to call");
                    headers[SettingsViewModel.MobilePage].Should().Be("Mobile connection");
                    headers[SettingsViewModel.LookupPage].Should().Be("Callsign lookup");

                    // Every visible page is in the sidebar once, under a group heading.
                    var visible = pages.Items.OfType<TabItem>().Where(t => t.IsVisible).Select(t => (string)t.Header!);
                    NavTitles(nav).Should().BeEquivalentTo(visible);
                    nav.Children.OfType<TextBlock>().Select(t => t.Text).Should().Contain("CONNECTIONS");

                    // Searching finds a setting inside a closed logbook section, and choosing it opens that section.
                    search.Text = "tqsl";
                    var hit = nav.Children.OfType<Button>().Should().NotBeEmpty().And.Subject.First();
                    hit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ((TabItem)pages.SelectedItem!).Header.Should().Be("Logbooks");
                    var lotw = ((TabItem)pages.SelectedItem!).GetLogicalDescendants().OfType<Expander>()
                        .Single(e => e.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "LoTW"));
                    lotw.IsExpanded.Should().BeTrue();

                    // The lookup choices are found by what people call them.
                    search.Text = "hamqth";
                    nav.Children.OfType<Button>().Should().NotBeEmpty().And.Subject.First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ((TabItem)pages.SelectedItem!).Header.Should().Be("Callsign lookup");

                    search.Text = "zzz no such setting";
                    nav.Children.OfType<Button>().Should().BeEmpty();
                    search.Text = string.Empty;
                    NavTitles(nav).Should().Contain("Logbooks");
                }
                finally
                {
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

    [Fact]
    public async Task SettingsWindow_NewSettings_EveryNameMarkedOnceAndLookedAtOnesRemembered()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-settings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        // Someone updating from a version before the dots: nothing seen yet.
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(NewSettingsTests.Quiet(new AppSettings { SetupComplete = true, SeenNewSettings = [] }));
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var saves = 0;
            host.Settings.Changed += _ => saves++;
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SettingsWindowTests).Assembly);
            await session.DispatchThenStop(host, () =>
            {
                var vm = new SettingsViewModel(host);
                vm.UnseenNewSettings.Should().BeEquivalentTo(NewSettings.Ids);
                var window = new SettingsWindow { DataContext = vm };
                window.Show();
                var pages = window.FindControl<TabControl>("Pages")!;

                // Every name in the list is on exactly one setting, section or page, and nothing else is marked.
                var marked = pages.Items.OfType<TabItem>().SelectMany(p => p.GetSelfAndLogicalDescendants().OfType<Control>())
                    .Where(c => NewSetting.GetId(c) is not null).ToList();
                marked.Select(c => NewSetting.GetId(c)).Should().BeEquivalentTo(NewSettings.Ids, "each name is marked once in SettingsWindow.axaml");
                marked.Should().AllSatisfy(c => (c is TabItem or Expander || (c is Grid g && g.Classes.Contains("field"))).Should()
                    .BeTrue($"{NewSetting.GetId(c)} is on a page, a section or a Grid.field"));

                // A mark this station never shows (Restore the log under --simulate, CPU drawing off Linux) counts as
                // seen at once; the others point the way from the sidebar until their page and section are opened.
                var nav = window.FindControl<StackPanel>("Nav")!;
                var shown = marked.Where(c => c.IsVisible && c.GetLogicalAncestors().OfType<Control>().TakeWhile(a => a is not TabControl).All(a => a.IsVisible)).ToList();
                marked.Count.Should().BeGreaterThan(shown.Count, "Restore the log is hidden in simulation, so the hidden path is covered too");
                shown.Should().NotBeEmpty("the busy-station setting is on the Contacts page on every platform");
                foreach (var c in shown)
                {
                    var page = c as TabItem ?? c.GetLogicalAncestors().OfType<TabItem>().First();
                    if (ReferenceEquals(pages.SelectedItem, page)) continue;
                    NavDot(nav, (string)page.Header!).Should().BeTrue($"the sidebar points at {page.Header} for {NewSetting.GetId(c)}");
                }
                foreach (var c in shown)
                {
                    pages.SelectedItem = c as TabItem ?? c.GetLogicalAncestors().OfType<TabItem>().First();
                    foreach (var e in c.GetLogicalAncestors().OfType<Expander>()) e.IsExpanded = true;
                    NavDot(nav, (string)((TabItem)pages.SelectedItem!).Header!).Should().BeFalse("the page has been looked at");
                }
                window.Close();
            }, CancellationToken.None);

            host.Settings.Current.SeenNewSettings.Should().BeEquivalentTo(NewSettings.Ids);
            NewSettings.AnyUnseen(host.Settings.Current).Should().BeFalse();
            new SettingsStore(Path.Combine(dir, "settings.json")).Load().SeenNewSettings.Should().BeEquivalentTo(NewSettings.Ids, "seen dots stay seen after a restart");
            saves.Should().Be(NewSettings.Ids.Count > 0 ? 1 : 0, "one save when the window closes, none when nothing was new");
        }
        finally
        {
            NewSettingsTests.ClearPool(database);
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }

    [Fact]
    public async Task SettingsWindow_NothingNew_ClosingDoesNotSave()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-settings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(NewSettingsTests.Quiet(new AppSettings { SetupComplete = true, SeenNewSettings = [.. NewSettings.Ids] }));
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var saves = 0;
            host.Settings.Changed += _ => saves++;
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SettingsWindowTests).Assembly);
            await session.DispatchThenStop(host, () =>
            {
                var vm = new SettingsViewModel(host);
                vm.UnseenNewSettings.Should().BeEmpty();
                var window = new SettingsWindow { DataContext = vm };
                window.Show();
                var nav = window.FindControl<StackPanel>("Nav")!;
                nav.GetLogicalDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Should().BeEmpty("no page has anything new");
                window.Close();
            }, CancellationToken.None);
            saves.Should().Be(0);
        }
        finally
        {
            NewSettingsTests.ClearPool(database);
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }

    [Fact]
    public async Task MainWindow_NewSettingsUnseen_MenuDotUntilLookedAt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-settings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(NewSettingsTests.Quiet(new AppSettings { SetupComplete = true, SeenNewSettings = [] }));
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SettingsWindowTests).Assembly);
            await session.DispatchThenStop(host, () =>
            {
                var vm = new MainViewModel(host);
                var main = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
                main.Show();
                try
                {
                    var dot = main.FindControl<Avalonia.Controls.Shapes.Ellipse>("MenuNewDot")!;
                    vm.HasNewSettings.Should().Be(NewSettings.Ids.Count > 0);
                    dot.IsVisible.Should().Be(NewSettings.Ids.Count > 0);

                    host.Settings.Update(s => NewSettings.MarkSeen(s, NewSettings.Ids));
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    vm.HasNewSettings.Should().BeFalse("every new setting has been looked at");
                    dot.IsVisible.Should().BeFalse();

                    // A later version adding a name brings the dot back; here, a list that lost its names does.
                    host.Settings.Update(s => s.SeenNewSettings = []);
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    vm.HasNewSettings.Should().Be(NewSettings.Ids.Count > 0);
                }
                finally
                {
                    main.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            NewSettingsTests.ClearPool(database);
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }

    private static bool NavDot(StackPanel nav, string title) =>
        nav.Children.OfType<Button>().Single(b => TitleOf(b) == title)
            .GetLogicalDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Any();

    private static string? TitleOf(Button b) =>
        b.Content is TextBlock t ? t.Text : (b.Content as Control)?.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault()?.Text;

    // A page with a new setting has a dot beside its title, so the title is the first text in the button.
    private static IEnumerable<string?> NavTitles(StackPanel nav) =>
        nav.Children.OfType<Button>().Select(b => b.Content is TextBlock t ? t.Text : (b.Content as Control)?.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault()?.Text);
}
