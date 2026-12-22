// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.History;

/// <summary>
/// When the operator listened on each band, from the band_watch table: so "not heard" can be told from "not listening".
/// A time window can wrap past midnight (23:00 to 01:00); its hours after midnight count towards the day it started.
/// Read-only once built.
/// </summary>
public sealed class ListeningHistory
{
    private readonly Dictionary<string, HashSet<(DateOnly Day, int Hour)>> _byBand = new(StringComparer.Ordinal);

    /// <summary>Builds the history; hours with no slots are skipped.</summary>
    /// <param name="hours">Listened hours on any band and mode.</param>
    public ListeningHistory(IEnumerable<ListenedHour> hours)
    {
        foreach (var h in hours)
        {
            if (h.Slots <= 0 || h.Hour is < 0 or > 23) continue;
            var band = h.Band.ToLowerInvariant();
            if (!_byBand.TryGetValue(band, out var set)) _byBand[band] = set = [];
            set.Add((h.Day, h.Hour));
            if (Since is null || h.Day < Since) Since = h.Day;
        }
    }

    /// <summary>The first UTC day with any listening, or null when there is none.</summary>
    public DateOnly? Since { get; }

    /// <summary>True when nothing has been recorded yet.</summary>
    public bool IsEmpty => Since is null;

    /// <summary>Distinct days on which the operator listened on <paramref name="band"/> in the window.</summary>
    /// <param name="band">ADIF band.</param>
    /// <param name="startHour">First UTC hour of the window.</param>
    /// <param name="hours">Width of the window in hours, 1 to 24.</param>
    public int DaysListened(string band, int startHour, int hours)
    {
        if (!_byBand.TryGetValue(band.ToLowerInvariant(), out var set)) return 0;
        return set.Select(x => WindowDay(x.Day, x.Hour, startHour, hours)).OfType<DateOnly>().Distinct().Count();
    }

    /// <summary>
    /// The day a window occasion belongs to: the day the window started, so 00:30 in a 23:00 to 01:00 window counts for
    /// the day before. Null when the hour is outside the window.
    /// </summary>
    /// <param name="day">UTC day of the hour.</param>
    /// <param name="hour">UTC hour.</param>
    /// <param name="startHour">First UTC hour of the window.</param>
    /// <param name="hours">Width of the window in hours, 1 to 24.</param>
    public static DateOnly? WindowDay(DateOnly day, int hour, int startHour, int hours)
    {
        if (hours >= 24) return day;
        var offset = ((hour - startHour) % 24 + 24) % 24;
        if (offset >= hours) return null;
        return hour < startHour ? day.AddDays(-1) : day;
    }
}
