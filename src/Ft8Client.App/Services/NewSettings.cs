// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Settings;

namespace Ft8Client.App.Services;

/// <summary>
/// Settings that are new in this version, shown with a blue dot until the operator has looked at them: on the ☰ menu
/// and its Settings item, on the sidebar page, on a closed Logbooks section and beside the setting itself.
/// </summary>
/// <remarks>
/// To mark a setting as new: add a name to <see cref="Ids"/>, and put <c>v:NewSetting.Id="that-name"</c> on the
/// setting's <c>Grid.field</c>, on an <c>Expander</c> (a whole new section) or on a <c>TabItem</c> (a whole new page)
/// in <c>SettingsWindow.axaml</c>. A test checks that every name here is on exactly one of those, and the other way
/// round. Names are never reused: someone who saw one keeps it seen. Take a name out a few releases later, once most
/// people have updated past it.
/// </remarks>
public static class NewSettings
{
    /// <summary>The settings marked as new, by name.</summary>
    public static readonly IReadOnlyList<string> Ids =
    [
        // Logbooks › Backups › Restore the log (after v0.1.1143).
        "log-restore",
        // Contacts › Station is busy › Let me call a station that is in a contact or has gone quiet (issue #342).
        "call-busy-stations",
        // Appearance › Drawing › Draw with the CPU instead of the graphics card (Linux only; hidden, so seen, elsewhere).
        "draw-with-cpu",
    ];

    /// <summary>
    /// The seen list to start from when a settings file has none (<see cref="AppSettings.SeenNewSettings"/> is null).
    /// A new install (setup not finished yet) has seen everything there is, so nothing reads as new to someone who
    /// has never seen Settings; a settings file from before the dots existed has seen none of them.
    /// </summary>
    public static List<string> Baseline(AppSettings settings, IEnumerable<string> ids) =>
        settings.SetupComplete ? [] : [.. ids.Distinct(StringComparer.Ordinal)];

    /// <summary>The names in <paramref name="ids"/> the operator has not looked at yet.</summary>
    public static IReadOnlyList<string> Unseen(AppSettings settings, IEnumerable<string> ids)
    {
        var seen = settings.SeenNewSettings;
        return seen is null ? [] : [.. ids.Where(id => !seen.Contains(id, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>True when any setting in <see cref="Ids"/> has not been looked at yet.</summary>
    public static bool AnyUnseen(AppSettings settings) => Unseen(settings, Ids).Count > 0;

    /// <summary>
    /// Adds <paramref name="ids"/> to the seen list (starting one if there is none), keeping it in order and without
    /// repeats. Returns false when there was nothing new to add, so the caller need not save.
    /// </summary>
    public static bool MarkSeen(AppSettings settings, IEnumerable<string> ids)
    {
        var seen = settings.SeenNewSettings ??= [];
        var added = false;
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id) || seen.Contains(id, StringComparer.Ordinal)) continue;
            seen.Add(id);
            added = true;
        }
        return added;
    }
}
