// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.Core.Localization;
using System.Globalization;

namespace Ft8Client.Core.Neighbours;

/// <summary>Sentences for the band menu's activity rows.</summary>
public static class BandOpeningText
{
    /// <summary>"1,240 spots", "1 spot"; estimated: "~1,240 spots".</summary>
    public static string Spots(int spots, bool estimated = false) =>
        (estimated ? "~" : "") + (spots == 1 ? Loc.F("{0} spot", 1) : Loc.F("{0} spots", spots.ToString("N0", CultureInfo.InvariantCulture)));

    /// <summary>
    /// The receivers' countries I need on the band: "You need Mongolia", "You need Brazil +2", or empty when there are none.
    /// </summary>
    public static string Need(IReadOnlyList<string> needed) => needed.Count switch
    {
        0 => string.Empty,
        1 => Loc.F("You need {0}", needed[0]),
        _ => Loc.F("You need {0} +{1}", needed[0], needed.Count - 1),
    };

    /// <summary>The need text for a narrow column: "Mongolia", "Brazil +2", or empty when there are none.</summary>
    public static string NeedShort(IReadOnlyList<string> needed) => needed.Count switch
    {
        0 => string.Empty,
        1 => needed[0],
        _ => string.Create(CultureInfo.InvariantCulture, $"{needed[0]} +{needed.Count - 1}"),
    };

    /// <summary>A spot count for a small grid cell: empty for none, "140", "1.2k", "12k".</summary>
    public static string Compact(int spots) => spots switch
    {
        <= 0 => string.Empty,
        < 1000 => spots.ToString(CultureInfo.InvariantCulture),
        < 10_000 => string.Create(CultureInfo.InvariantCulture, $"{Math.Floor(spots / 100.0) / 10:0.#}k"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{spots / 1000}k"),
    };

    /// <summary>The line that stands in for bands with no spots: "No spots on 160 m, 80 m and 60 m.", or empty.</summary>
    /// <param name="bands">Display names of the quiet bands, in band order.</param>
    public static string Quiet(IReadOnlyList<string> bands) => bands.Count switch
    {
        0 => string.Empty,
        1 => Loc.F("No spots on {0}.", bands[0]),
        _ => Loc.F("No spots on {0} and {1}.", string.Join(", ", bands.Take(bands.Count - 1)), bands[^1]),
    };

    /// <summary>The tooltip for the need text: every country, most spots first.</summary>
    public static string NeedTip(IReadOnlyList<string> needed) =>
        needed.Count == 0 ? string.Empty : Loc.F("Stations near you are heard in these countries, which you have no contact with on this band: {0}.", string.Join(", ", needed));

    /// <summary>
    /// What a band's row says when it has no reports to show yet: "Not checked yet" while it waits for its first sample,
    /// "Last checked 40 min ago" when its last sample is older than the band menu's window, "Set your grid in Settings",
    /// or empty when its reports are being received. Never "No spots": that would read as a measured, closed band.
    /// </summary>
    /// <param name="feed">How the reports are followed.</param>
    /// <param name="followed">True when this band's reports are being received (followed, or sampled in the window).</param>
    /// <param name="lastSampledUtc">When the band's last sample ended, UTC, or null when it has not been sampled.</param>
    /// <param name="nowUtc">Now.</param>
    public static string NotFollowed(BandActivityFeed feed, bool followed, DateTime? lastSampledUtc = null, DateTime nowUtc = default) => feed switch
    {
        _ when followed => string.Empty,
        BandActivityFeed.WaitingForGrid => Loc.T("Set your grid in Settings"),
        BandActivityFeed.CurrentBandOnly or BandActivityFeed.Stopped => LastChecked(lastSampledUtc, nowUtc),
        _ => string.Empty,
    };

    /// <summary>"Not checked yet" for a band never sampled, otherwise "Last checked 40 min ago" or "Last checked 3 h ago".</summary>
    /// <param name="lastSampledUtc">When the band's last sample ended, UTC, or null.</param>
    /// <param name="nowUtc">Now.</param>
    public static string LastChecked(DateTime? lastSampledUtc, DateTime nowUtc) =>
        lastSampledUtc is { } t ? Loc.F("Last checked {0} ago", Ago(nowUtc - t)) : Loc.T("Not checked yet");

    /// <summary>A short age: "under 1 min", "6 min", "3 h", "2 d".</summary>
    /// <param name="age">How long ago.</param>
    public static string Ago(TimeSpan age) => age switch
    {
        _ when age < TimeSpan.FromMinutes(1) => Loc.T("under 1 min"),
        _ when age < TimeSpan.FromHours(2) => Loc.F("{0} min", (int)age.TotalMinutes),
        _ when age < TimeSpan.FromDays(2) => Loc.F("{0} h", (int)age.TotalHours),
        _ => Loc.F("{0} d", (int)age.TotalDays),
    };

    /// <summary>The tooltip for <see cref="NotFollowed"/>.</summary>
    /// <param name="feed">How the reports are followed.</param>
    public static string NotFollowedTip(BandActivityFeed feed) => feed switch
    {
        BandActivityFeed.WaitingForGrid =>
            Loc.T("Set a valid grid square in Settings › Station. Band activity uses stations within 300 miles of that grid and follows changes to it."),
        BandActivityFeed.CurrentBandOnly or BandActivityFeed.Stopped =>
            Loc.T("PSK Reporter sends too many reports to follow every band at once, so Costas listens to the other bands one at a time, 30 seconds each. Until this band is checked again, Costas does not know whether anyone near you is heard on it."),
        _ => string.Empty,
    };

    /// <summary>The tooltip: where the numbers come from.</summary>
    /// <param name="units">For the radius.</param>
    /// <param name="sampledFor">How long the band was listened to, when its numbers are estimated from samples.</param>
    /// <param name="sampledUtc">When the band's latest sample ended, UTC, for its age ("Sampled 30 seconds, 6 min ago.").</param>
    /// <param name="nowUtc">Now, for the age.</param>
    public static string Basis(DistanceUnit units, TimeSpan? sampledFor = null, DateTime? sampledUtc = null, DateTime nowUtc = default) =>
        Loc.F("PSK Reporter spots of stations within {0} of you, last 15 minutes. ", (units == DistanceUnit.Miles ? Loc.T("300 miles") : Loc.T("480 km")))
        + (sampledFor is { } t
            ? Loc.F("Estimated: PSK Reporter sends too many reports to follow every band at once, so Costas listens to each band in turn and scales up what it heard (this band: {0} in the last 15 minutes). ", Listened(t))
              + (sampledUtc is { } at ? Loc.F("Sampled {0}, {1} ago. ", Listened(t), Ago(nowUtc - at)) : string.Empty)
            : string.Empty)
        + Loc.T("Darker continents heard them more. \"You need\" means no contact with that country on that band in your log.");

    // "45 seconds", "1 minute 30 seconds".
    private static string Listened(TimeSpan t)
    {
        var seconds = (int)Math.Round(t.TotalSeconds);
        var (m, sec) = (seconds / 60, seconds % 60);
        var minutes = m == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{m} {(m == 1 ? "minute" : "minutes")}");
        var secs = sec == 0 && m > 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{sec} {(sec == 1 ? "second" : "seconds")}");
        return string.Join(' ', new[] { minutes, secs }.Where(x => x.Length > 0));
    }
}
