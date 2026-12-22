// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Localization;
using System.Globalization;
using Ft8Client.Core.Bands;

namespace Ft8Client.Core.History;

/// <summary>
/// Turns a country's receive history into one plain sentence about when to look for it:
/// "Heard 6 times, always on 20 m between 13:00 and 15:00 UTC, last heard 3 Oct." Costas only hears a band while the
/// operator is on it, so with a <see cref="ListeningHistory"/> a second sentence says how often it was heard when they
/// listened: "Heard on 20 m on 6 of the 9 days you listened there between 13:00 and 15:00 UTC." A band and window never
/// listened to is called unwatched, never empty.
/// </summary>
public static class WhenToLook
{
    /// <summary>Share of occasions a band or time window needs to be called "mostly" or "usually".</summary>
    public const double MostlyShare = 0.6;

    /// <summary>The widest time window, in hours, worth naming.</summary>
    public const int MaxWindowHours = 4;

    /// <summary>Describes the history, or returns null when there is none.</summary>
    /// <param name="h">The history.</param>
    /// <param name="nowUtc">Now, to word the last date ("today", or with the year when it was another year).</param>
    /// <param name="entityName">When given, the sentence starts "Mongolia: heard …".</param>
    /// <param name="listening">When the operator listened on each band; null or empty leaves the exposure sentence out.</param>
    public static string? Describe(EntityHeardHistory? h, DateTime nowUtc, string? entityName = null, ListeningHistory? listening = null)
    {
        if (h is null || h.Times <= 0) return null;
        string body;
        if (h.Times == 1)
        {
            var (day, isDate) = Day(h.LastHeardUtc, nowUtc);
            var (band, at) = (BandPlan.Display(h.LastBand), h.LastHeardUtc.ToString("HH:mm", CultureInfo.InvariantCulture));
            body = isDate ? Loc.F("Heard once, on {0} at {1} UTC on {2}.", band, at, day) : Loc.F("Heard once, on {0} at {1} UTC {2}.", band, at, day);
        }
        else
        {
            var (band, bandAlways) = BandPhrase(h);
            var window = Window(h.ByHour, h.Times);
            string pattern;
            if (bandAlways && window is { Always: true } w0) pattern = Loc.F("always on {0} between {1} and {2} UTC", band, Hour(w0.Start), Hour(w0.Start + w0.Hours));
            else
            {
                var bandText = bandAlways ? Loc.F("always on {0}", band) : band;
                var timeText = window is { } w ? Loc.F("{0} {1}–{2} UTC", (w.Always ? Loc.T("always") : Loc.T("usually")), Hour(w.Start), Hour(w.Start + w.Hours)) : Loc.T("at different times of day");
                pattern = $"{bandText}, {timeText}";
            }
            body = Loc.F("Heard {0} times, {1}, last heard {2}.", h.Times, pattern, Day(h.LastHeardUtc, nowUtc).Text);
            if (Exposure(h, listening, nowUtc) is { } exposure) body += " " + exposure;
        }
        return entityName is null ? body : $"{entityName}: {char.ToLowerInvariant(body[0])}{body[1..]}";
    }

    /// <summary>
    /// The narrowest window of up to <see cref="MaxWindowHours"/> UTC hours (wrapping at midnight) that holds every
    /// occasion, or failing that at least <see cref="MostlyShare"/> of them; null when no such window exists.
    /// </summary>
    public static (int Start, int Hours, bool Always)? Window(IReadOnlyList<int> byHour, int total)
    {
        if (total <= 0 || byHour.Count != 24) return null;
        (int Start, int Hours)? usual = null;
        for (var width = 1; width <= MaxWindowHours; width++)
        {
            var bestStart = 0;
            var best = -1;
            for (var start = 0; start < 24; start++)
            {
                var sum = 0;
                for (var i = 0; i < width; i++) sum += byHour[(start + i) % 24];
                if (sum > best)
                {
                    best = sum;
                    bestStart = start;
                }
            }
            if (best >= total) return (bestStart, width, true);
            if (usual is null && best >= MostlyShare * total) usual = (bestStart, width);
        }
        return usual is { } u ? (u.Start, u.Hours, false) : null;
    }

    /// <summary>
    /// How often the country was heard when the operator listened, on its most-heard band and in that band's usual time
    /// window, counted from the first day with listening data; null without listening data or occasions.
    /// </summary>
    private static string? Exposure(EntityHeardHistory h, ListeningHistory? listening, DateTime nowUtc)
    {
        if (listening?.Since is not { } since || h.Occasions is not { Count: > 0 } occasions) return null;
        var top = TopBand(h);
        var onBand = occasions.Where(o => string.Equals(o.Band, top, StringComparison.OrdinalIgnoreCase)).ToList();
        var byHour = new int[24];
        foreach (var o in onBand) byHour[o.HourUtc.Hour]++;
        var (start, hours) = Window(byHour, onBand.Count) is { } w ? (w.Start, w.Hours) : (0, 24);
        var band = BandPlan.Display(top);
        var within = hours >= 24 ? string.Empty : Loc.F(" between {0} and {1} UTC", Hour(start), Hour(start + hours));
        var listened = listening.DaysListened(top, start, hours);
        if (listened == 0)
            return Loc.F("You have not listened on {0}{1} since {2}, so Costas cannot tell whether it is heard there.", band, within,
                Loc.Date(since.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), since.Year == nowUtc.Year ? "d MMM" : "d MMM yyyy"));
        var heard = onBand.Select(o => ListeningHistory.WindowDay(DateOnly.FromDateTime(o.HourUtc), o.HourUtc.Hour, start, hours))
                          .OfType<DateOnly>().Where(d => d >= since).Distinct().Count();
        // A decode implies listening, but the journal and band_watch are written apart: never claim more days heard than listened.
        heard = Math.Min(heard, listened);
        if (listened == 1)
            return heard == 1 ? Loc.F("Heard on {0} on the only day you listened there{1}.", band, within)
                              : Loc.F("Not heard on {0} on the only day you listened there{1}.", band, within);
        return Loc.F("Heard on {0} on {1} of the {2} days you listened there{3}.", band, heard, listened, within);
    }

    private static string TopBand(EntityHeardHistory h)
    {
        var order = BandPlan.Bands.Select(b => b.Band).ToList();
        return h.ByBand.OrderByDescending(p => p.Value).ThenBy(p => order.IndexOf(p.Key) is var i and >= 0 ? i : int.MaxValue).First().Key;
    }

    private static (string Text, bool Always) BandPhrase(EntityHeardHistory h)
    {
        var top = TopBand(h);
        var n = h.ByBand[top];
        var shown = BandPlan.Display(top);
        if (n >= h.Times) return (shown, true);
        if (n >= MostlyShare * h.Times) return (Loc.F("mostly on {0}", shown), false);
        return (Loc.F("on several bands, most often {0}", shown), false);
    }

    private static string Hour(int h) => $"{h % 24:00}:00";

    private static (string Text, bool IsDate) Day(DateTime utc, DateTime nowUtc)
    {
        if (utc.Date == nowUtc.Date) return (Loc.T("today"), false);
        if (utc.Date == nowUtc.Date.AddDays(-1)) return (Loc.T("yesterday"), false);
        return (Loc.Date(utc, utc.Year == nowUtc.Year ? "d MMM" : "d MMM yyyy"), true);
    }
}
