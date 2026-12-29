// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.LogicalTree;

namespace Ft8Client.App.Views;

/// <summary>
/// The blue "new setting" dots in one Settings window. A setting counts as looked at once its page is shown with
/// its Logbooks section open. Its own dot stays until the window closes, so it does not vanish under the operator's
/// eyes; the dots that only point the way (sidebar page, closed section) go as soon as it has been looked at.
/// </summary>
internal sealed class NewSettingMarks
{
    private readonly TabControl _pages;
    private readonly List<Mark> _marks = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Dictionary<Expander, Ellipse> _sectionDots = [];

    /// <summary>Finds the marked controls for <paramref name="unseen"/> and puts their dots on.</summary>
    public NewSettingMarks(TabControl pages, IEnumerable<string> unseen)
    {
        _pages = pages;
        var wanted = new HashSet<string>(unseen, StringComparer.Ordinal);
        foreach (var page in pages.Items.OfType<TabItem>())
        {
            foreach (var c in page.GetSelfAndLogicalDescendants().OfType<Control>())
            {
                if (NewSetting.GetId(c) is not { } id || !wanted.Remove(id)) continue;
                // A setting this station never sees (a hidden page, a field shown only in some cases) has nothing
                // to point at, so it counts as looked at rather than leaving a dot on the menu that cannot be cleared.
                if (Hidden(c, page)) _seen.Add(id);
                else _marks.Add(new Mark(id, c, page, c.GetLogicalAncestors().OfType<Expander>().ToList()));
            }
        }
        // A name with nothing marked in this window would otherwise keep the menu's dot on for good.
        _seen.UnionWith(wanted);
        foreach (var m in _marks) PutDot(m);
        Refresh();
    }

    /// <summary>Names looked at in this window (or that cannot be shown), to remember when it closes.</summary>
    public IReadOnlyCollection<string> Seen => _seen;

    /// <summary>The Logbooks sections holding a dot, so the window can refresh when one is opened.</summary>
    public IEnumerable<Expander> Sections => _sectionDots.Keys;

    /// <summary>True while <paramref name="page"/> holds a new setting not looked at yet (its sidebar dot).</summary>
    public bool PageHasNew(TabItem page) => _marks.Any(m => ReferenceEquals(m.Page, page) && !_seen.Contains(m.Id));

    /// <summary>True when <paramref name="target"/> is a new setting with a dot in this window (its search result shows one too).</summary>
    public bool IsNew(Control target) => _marks.Any(m => ReferenceEquals(m.Target, target));

    /// <summary>
    /// Counts what is on screen now as looked at and updates the section dots. Returns true when something new was
    /// looked at, so the sidebar's dots need drawing again.
    /// </summary>
    public bool Refresh()
    {
        var changed = false;
        foreach (var m in _marks)
        {
            if (_seen.Contains(m.Id) || !ReferenceEquals(_pages.SelectedItem, m.Page)) continue;
            if (m.Sections.Any(e => !ReferenceEquals(e, m.Target) && !e.IsExpanded)) continue;
            changed |= _seen.Add(m.Id);
        }
        foreach (var (section, dot) in _sectionDots)
            dot.IsVisible = _marks.Any(m => ReferenceEquals(m.Target, section) || (m.Sections.Contains(section) && !_seen.Contains(m.Id)));
        return changed;
    }

    private void PutDot(Mark m)
    {
        switch (m.Target)
        {
            case Grid g when g.Classes.Contains("field"):
                // In the label column, before the label, which moves over to make room.
                if (g.Children.OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("label")) is { } label) label.Margin = new Thickness(14, 6, 12, 0);
                var dot = NewSetting.Dot(new Thickness(0, 12, 0, 0));
                dot.HorizontalAlignment = HorizontalAlignment.Left;
                dot.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetColumn(dot, 0);
                g.Children.Add(dot);
                break;
            case Expander e:
                SectionDot(e);
                break;
        }
        // A setting inside a closed section: the section's header points to it.
        foreach (var section in m.Sections) SectionDot(section);
    }

    private void SectionDot(Expander e)
    {
        if (_sectionDots.ContainsKey(e) || e.Header is not Control header) return;
        var dot = NewSetting.Dot(new Thickness(0, 0, 8, 0));
        e.Header = null;
        var row = new DockPanel();
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
        row.Children.Add(header);
        e.Header = row;
        _sectionDots[e] = dot;
    }

    private static bool Hidden(Control c, TabItem page)
    {
        for (ILogical? x = c; x is not null; x = x.LogicalParent)
        {
            if (x is Control { IsVisible: false }) return true;
            if (ReferenceEquals(x, page)) return false;
        }
        return false;
    }

    private sealed record Mark(string Id, Control Target, TabItem Page, IReadOnlyList<Expander> Sections);
}
