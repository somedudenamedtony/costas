// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Ft8Client.App.Views;

namespace Ft8Client.App.Tests;

public class NewSettingMarksTests
{
    // Pages like Settings': a plain page with a field, a page with a closed section holding a field, a whole new
    // page, a hidden field and a field nobody marked.
    private sealed class Fixture
    {
        public TabControl Pages { get; } = new();
        public TabItem Station { get; } = new() { Header = "Station" };
        public TabItem Logbooks { get; } = new() { Header = "Logbooks" };
        public TabItem Fresh { get; } = new() { Header = "Fresh" };
        public Grid PlainField { get; } = Field("Plain", "plain");
        public Grid OldField { get; } = Field("Old", null);
        public Grid HiddenField { get; } = Field("Hidden", "hidden");
        public Grid SectionField { get; } = Field("In section", "in-section");
        public Expander Section { get; } = new() { Header = new TextBlock { Text = "Backups" } };
        public Expander NewSection { get; } = new() { Header = new TextBlock { Text = "Brand new" } };

        public Fixture()
        {
            HiddenField.IsVisible = false;
            Section.Content = new StackPanel { Children = { SectionField } };
            NewSetting.SetId(NewSection, "new-section");
            NewSection.Content = new StackPanel { Children = { Field("Inside new section", null) } };
            NewSetting.SetId(Fresh, "fresh-page");
            Station.Content = new StackPanel { Children = { PlainField, OldField, HiddenField } };
            Logbooks.Content = new StackPanel { Children = { Section, NewSection } };
            Fresh.Content = new StackPanel { Children = { Field("Anything", null) } };
            Pages.Items.Add(Station);
            Pages.Items.Add(Logbooks);
            Pages.Items.Add(Fresh);
        }

        private static Grid Field(string label, string? id)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("210,*"), Classes = { "field" } };
            g.Children.Add(new TextBlock { Text = label, Classes = { "label" } });
            var box = new TextBox();
            Grid.SetColumn(box, 1);
            g.Children.Add(box);
            if (id is not null) NewSetting.SetId(g, id);
            return g;
        }
    }

    private static Task Run(Action<Fixture, Window> test)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(NewSettingMarksTests).Assembly);
        return session.Dispatch(() =>
        {
            var f = new Fixture();
            var window = new Window { Width = 900, Height = 640, Content = f.Pages };
            window.Show();
            try
            {
                test(f, window);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    private static Ellipse? Dot(Control c) => c.GetLogicalDescendants().OfType<Ellipse>().FirstOrDefault(e => e.Classes.Contains("newdot"));

    private static bool SectionDotShown(Expander e) => e.Header is Control h && Dot(h) is { IsVisible: true };

    [Fact]
    public Task NewSettingMarks_UnseenField_DotBesideItsLabelAndPageDotUntilShown() => Run((f, _) =>
    {
        f.Pages.SelectedItem = f.Logbooks;
        var marks = new NewSettingMarks(f.Pages, ["plain"]);

        Dot(f.PlainField).Should().NotBeNull("the new setting has its dot");
        Grid.GetColumn(Dot(f.PlainField)!).Should().Be(0);
        f.PlainField.Children.OfType<TextBlock>().Single().Margin.Left.Should().BeGreaterThan(0, "the label moves over for the dot");
        Dot(f.OldField).Should().BeNull("a setting not marked has none");
        marks.PageHasNew(f.Station).Should().BeTrue("the sidebar points at the page until it has been shown");
        marks.Seen.Should().BeEmpty();

        f.Pages.SelectedItem = f.Station;
        marks.Refresh().Should().BeTrue();
        marks.Seen.Should().Equal("plain");
        marks.PageHasNew(f.Station).Should().BeFalse("the page has been looked at");
        Dot(f.PlainField).Should().NotBeNull("the setting keeps its dot while the window is open");
        marks.IsNew(f.PlainField).Should().BeTrue();
        marks.Refresh().Should().BeFalse("nothing more to look at");
    });

    [Fact]
    public Task NewSettingMarks_FieldInClosedSection_SeenOnlyOnceTheSectionOpens() => Run((f, _) =>
    {
        f.Pages.SelectedItem = f.Logbooks;
        var marks = new NewSettingMarks(f.Pages, ["in-section"]);

        marks.Sections.Should().Contain(f.Section);
        SectionDotShown(f.Section).Should().BeTrue("the closed section points at the setting inside");
        marks.Seen.Should().BeEmpty("the page is shown but the setting is still folded away");
        marks.PageHasNew(f.Logbooks).Should().BeTrue();
        // The header keeps its words, so search still finds the section by name.
        f.Section.Header.Should().BeAssignableTo<Control>().Which.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("Backups");

        f.Section.IsExpanded = true;
        marks.Refresh().Should().BeTrue();
        marks.Seen.Should().Equal("in-section");
        SectionDotShown(f.Section).Should().BeFalse("the section's dot only pointed the way");
        Dot(f.SectionField).Should().NotBeNull("the setting itself keeps its dot");
        marks.PageHasNew(f.Logbooks).Should().BeFalse();
    });

    [Fact]
    public Task NewSettingMarks_FieldInOpenSectionOnAnotherPage_NotSeenUntilThatPageShows() => Run((f, _) =>
    {
        f.Section.IsExpanded = true;
        f.Pages.SelectedItem = f.Station;
        var marks = new NewSettingMarks(f.Pages, ["in-section"]);
        marks.Seen.Should().BeEmpty();
        f.Pages.SelectedItem = f.Logbooks;
        marks.Refresh().Should().BeTrue();
        marks.Seen.Should().Equal("in-section");
    });

    [Fact]
    public Task NewSettingMarks_NewSection_DotStaysOnItsHeaderAfterPageShown() => Run((f, _) =>
    {
        f.Pages.SelectedItem = f.Station;
        var marks = new NewSettingMarks(f.Pages, ["new-section"]);
        SectionDotShown(f.NewSection).Should().BeTrue();
        marks.PageHasNew(f.Logbooks).Should().BeTrue();

        f.Pages.SelectedItem = f.Logbooks;
        marks.Refresh();
        // A section's header is on view without opening it.
        marks.Seen.Should().Equal("new-section");
        SectionDotShown(f.NewSection).Should().BeTrue("a new section keeps its own dot while the window is open");
        marks.PageHasNew(f.Logbooks).Should().BeFalse();
    });

    [Fact]
    public Task NewSettingMarks_NewPage_SidebarDotUntilOpened() => Run((f, _) =>
    {
        f.Pages.SelectedItem = f.Station;
        var marks = new NewSettingMarks(f.Pages, ["fresh-page"]);
        marks.PageHasNew(f.Fresh).Should().BeTrue();
        marks.PageHasNew(f.Station).Should().BeFalse();
        f.Pages.SelectedItem = f.Fresh;
        marks.Refresh().Should().BeTrue();
        marks.PageHasNew(f.Fresh).Should().BeFalse();
        marks.Seen.Should().Equal("fresh-page");
    });

    [Fact]
    public Task NewSettingMarks_HiddenOrMissing_CountAsSeenWithNoDot() => Run((f, _) =>
    {
        f.Pages.SelectedItem = f.Logbooks;
        var marks = new NewSettingMarks(f.Pages, ["hidden", "no-such-setting"]);
        // Neither can ever be shown, so they must not keep a dot on the menu that the operator cannot clear.
        marks.Seen.Should().BeEquivalentTo("hidden", "no-such-setting");
        Dot(f.HiddenField).Should().BeNull();
        marks.PageHasNew(f.Station).Should().BeFalse();
    });

    [Fact]
    public Task NewSettingMarks_HiddenPage_CountsAsSeen() => Run((f, _) =>
    {
        f.Fresh.IsVisible = false;
        var marks = new NewSettingMarks(f.Pages, ["fresh-page"]);
        marks.Seen.Should().Equal("fresh-page");
        marks.PageHasNew(f.Fresh).Should().BeFalse();
    });

    [Fact]
    public Task NewSettingMarks_AlreadySeen_NoDotsAnywhere() => Run((f, _) =>
    {
        var marks = new NewSettingMarks(f.Pages, []);
        f.Pages.GetLogicalDescendants().OfType<Ellipse>().Should().BeEmpty();
        marks.Sections.Should().BeEmpty();
        marks.Seen.Should().BeEmpty();
        foreach (var page in f.Pages.Items.OfType<TabItem>()) marks.PageHasNew(page).Should().BeFalse();
    });

    [Fact]
    public Task NewSettingMarks_Dot_NamedForScreenReaders() => Run((f, _) =>
    {
        new NewSettingMarks(f.Pages, ["plain"]);
        Avalonia.Automation.AutomationProperties.GetName(Dot(f.PlainField)!).Should().Be("New setting");
    });
}
