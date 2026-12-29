// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using Ft8Client.Core.Geo;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Messages;
using Ft8Client.Core.Neighbours;

namespace Ft8Client.Core.Awards;

/// <summary>
/// Counts progress toward QRZ.com's operating awards, by the rules QRZ publishes
/// (https://www.qrz.com/page/qrz-operating-awards, read 2026-12-29). QRZ credits only contacts its own logbook confirms,
/// and it confirms LoTW confirmations the operator imports into it, so "confirmed" here is a QRZ Logbook confirmation or
/// a LoTW one (<see cref="Counts"/>), whatever the confirmed-by setting says. The two awards that need both stations to
/// keep a QRZ Logbook (30 Years, World Radio Friendship) count QRZ Logbook confirmations only. Pure: no I/O.
/// </summary>
public static class QrzAwardBuilder
{
    /// <summary>Entities for the DX World Award, grids for Grid Squared.</summary>
    public const int HundredGoal = 100;

    /// <summary>The counties award and its endorsements, in order.</summary>
    public static readonly IReadOnlyList<int> CountyGoals = [100, 250, 500, 1000, 1500, 2000, 2500, 3000];

    /// <summary>Contacts for 30 Years of QRZ.</summary>
    public const int ThirtyYearsGoal = 30;

    /// <summary>Contacts for the World Radio Friendship Award.</summary>
    public const int FriendshipGoal = 25;

    /// <summary>Days for 12 Days of QRZ.</summary>
    public const int TwelveDaysGoal = 12;

    /// <summary>Stations for the 250th Anniversary of the United States award.</summary>
    public const int Usa250Goal = 250;

    /// <summary>The year the 250th Anniversary award counts.</summary>
    public const int Usa250Year = 2026;

    /// <summary>The six continents of the World Continents Award, in QRZ's order.</summary>
    public static readonly IReadOnlyList<string> Continents = ["AF", "AS", "EU", "NA", "SA", "OC"];

    /// <summary>Credits each Master of Radio Communications award needs, by continent.</summary>
    public static readonly IReadOnlyDictionary<string, int> MrcGoals = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["AF"] = 76, ["AS"] = 54, ["EU"] = 66, ["NA"] = 49, ["OC"] = 60, ["SA"] = 30,
    };

    /// <summary>
    /// Country-file keys of the DXCC entities the 250th Anniversary award accepts (QRZ lists DXCC 291, 6, 110, 9, 103,
    /// 202 and 285): the United States, Alaska, Hawaii, American Samoa, Guam, Puerto Rico and the US Virgin Islands.
    /// </summary>
    public static readonly IReadOnlySet<string> Usa250Entities = new HashSet<string>(StringComparer.Ordinal) { Entity.UsaKey, "KL", "KH6", "KH8", "KH2", "KP4", "KP2" };

    /// <summary>Country-file keys of the entities whose contacts carry US counties: the United States, Alaska and Hawaii.</summary>
    public static readonly IReadOnlySet<string> CountyEntities = new HashSet<string>(StringComparer.Ordinal) { Entity.UsaKey, "KL", "KH6" };

    /// <summary>Country-file key of the United Nations HQ (4U1UN, DXCC 289).</summary>
    public const string UnHqKey = "4U1U";

    /// <summary>Country-file key of the ITU HQ (4U1ITU, DXCC 117).</summary>
    public const string ItuHqKey = "4U1I";

    /// <summary>True when QRZ credits the contact: its QRZ Logbook confirms it, or LoTW does.</summary>
    public static bool Counts(LogContact c) => c.QrzConfirmed || c.LotwConfirmed;

    /// <summary>Builds the summary.</summary>
    /// <param name="contacts">Logged contacts. Contacts without an entity key are looked up by call.</param>
    /// <param name="countries">The country file: entities and their continents.</param>
    /// <param name="nowUtc">Now, for which 12 Days edition is current and whether the 250th Anniversary is still shown.</param>
    public static QrzAwardSummary Build(IEnumerable<LogContact> contacts, CountryFile countries, DateTime nowUtc)
    {
        var entities = new Tally();
        var grids = new Tally();
        var states = new Tally();
        var counties = new Tally();
        var continents = new Tally();
        var credits = new Dictionary<string, Tally>(StringComparer.Ordinal);
        var unHq = AwardItemStatus.NotWorked;
        var ituHq = AwardItemStatus.NotWorked;
        int thirtyWorked = 0, qrzConfirmed = 0, withoutCounty = 0;
        var season = TwelveDaysSeason(nowUtc);
        var days = new Tally();
        var usa = new Tally();

        foreach (var c in contacts)
        {
            var match = countries.Lookup(c.Call);
            var key = c.EntityKey is { Length: > 0 } k ? k : match?.Entity.Key;
            var entity = key is null ? null : match is not null && match.Entity.Key == key ? match.Entity : countries.FindByKey(key);
            var band = c.Band.ToLowerInvariant();
            var confirmed = Counts(c);
            thirtyWorked++;
            if (c.QrzConfirmed) qrzConfirmed++;
            if (Grid.Grid4(c.Grid) is { } g) grids.Add(g, confirmed);
            if (c.DateUtc >= season.Start && c.DateUtc < season.End) days.Add(c.DateUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), confirmed);
            if (key is null) continue;

            entities.Add(key, confirmed);
            if (StateOf(key, c.Region) is { } st) states.Add(st, confirmed);
            if (CountyEntities.Contains(key))
            {
                if (CountyKey(c.County) is { } county) counties.Add(county, confirmed);
                else withoutCounty++;
            }
            if (entity is not null && MrcGoals.ContainsKey(entity.Continent))
            {
                continents.Add(entity.Continent, confirmed);
                if (!credits.TryGetValue(entity.Continent, out var t)) credits[entity.Continent] = t = new Tally();
                t.Add(key + "|" + band, confirmed);
            }
            if (key == UnHqKey) unHq = Raise(unHq, confirmed);
            if (key == ItuHqKey) ituHq = Raise(ituHq, confirmed);
            if (c.DateUtc.Year == Usa250Year && Usa250Entities.Contains(key)) usa.Add(Callsign.Normalize(c.Call) + "|" + band, confirmed);
        }

        var entityItems = countries.Entities.Select(e => new AwardItem(e.Key, e.Name)).OrderBy(i => i.Name, StringComparer.Ordinal).ToList();
        var stateItems = UsStates.Names.Select(p => new AwardItem(p.Key, p.Value)).OrderBy(i => i.Name, StringComparer.Ordinal).ToList();
        var continentItems = Continents.Select(c => new AwardItem(c, NeighbourText.Continent(c))).ToList();
        var mrc = Continents.Select(ct => credits.TryGetValue(ct, out var t)
                ? new MrcRegion(ct, t.Worked.Count, t.Confirmed.Count, MrcGoals[ct])
                : new MrcRegion(ct, 0, 0, MrcGoals[ct]))
            .ToList();
        var countyGoal = CountyGoals.FirstOrDefault(n => n > counties.Confirmed.Count, CountyGoals[^1]);
        var twelve = new TwelveDaysProgress(season.Edition, season.Start, season.End, days.Worked.Count, days.Confirmed.Count,
            nowUtc >= season.Start && nowUtc < season.End);
        // Kept through the following year so confirmations that arrive late still show; gone after that.
        var usa250 = nowUtc.Year <= Usa250Year + 1 ? Count("250th Anniversary of the United States", usa.Worked.Count, usa.Confirmed.Count, Usa250Goal) : null;

        return new QrzAwardSummary(
            Progress("DX World Award", entities, HundredGoal, entityItems),
            Count("Grid Squared Award", grids.Worked.Count, grids.Confirmed.Count, HundredGoal),
            Progress("United States Award", states, UsStates.Names.Count, stateItems),
            new CountyProgress(counties.Worked.Count, counties.Confirmed.Count, countyGoal, withoutCounty),
            Progress("World Continents Award", continents, Continents.Count, continentItems),
            mrc, unHq, ituHq,
            Count("30 Years of QRZ", thirtyWorked, qrzConfirmed, ThirtyYearsGoal),
            Count("World Radio Friendship Award", thirtyWorked, qrzConfirmed, FriendshipGoal),
            twelve, usa250, qrzConfirmed);
    }

    /// <summary>
    /// The US state a contact counts for in QRZ's United States Award, or null: as for WAS (Alaska and Hawaii count with no
    /// state logged), and a contact with the District of Columbia counts as Maryland.
    /// </summary>
    public static string? StateOf(string entityKey, string? region)
    {
        if (entityKey == Entity.UsaKey && region?.Trim() is { } r
            && (string.Equals(r, "DC", StringComparison.OrdinalIgnoreCase) || string.Equals(r, "District of Columbia", StringComparison.OrdinalIgnoreCase)))
        {
            return "MD";
        }
        return AwardBuilder.StateOf(entityKey, region);
    }

    /// <summary>
    /// The county a CNTY value names, compared without case or extra spaces ("MT, Gallatin" and "mt,GALLATIN" are one
    /// county), or null when it is empty or does not name a state and a county.
    /// </summary>
    public static string? CountyKey(string? cnty)
    {
        if (string.IsNullOrWhiteSpace(cnty)) return null;
        var comma = cnty.IndexOf(',', StringComparison.Ordinal);
        if (comma <= 0 || comma == cnty.Length - 1) return null;
        var state = cnty[..comma].Trim().ToUpperInvariant();
        var county = string.Join(' ', cnty[(comma + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        return state.Length == 0 || county.Length == 0 ? null : state + "," + county;
    }

    /// <summary>
    /// The 12 Days of QRZ season that is running at <paramref name="nowUtc"/> (1 December to the end of February), or the
    /// last one when none is running. QRZ names an edition by the year its December falls in.
    /// </summary>
    public static (int Edition, DateTime Start, DateTime End) TwelveDaysSeason(DateTime nowUtc)
    {
        var edition = nowUtc.Month == 12 ? nowUtc.Year : nowUtc.Year - 1;
        var start = new DateTime(edition, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        return (edition, start, new DateTime(edition + 1, 3, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    private static AwardItemStatus Raise(AwardItemStatus s, bool confirmed) =>
        confirmed ? AwardItemStatus.Confirmed : s == AwardItemStatus.NotWorked ? AwardItemStatus.Worked : s;

    private static AwardProgress Count(string title, int worked, int confirmed, int goal) => new(title, null, worked, confirmed, goal, null, [], []);

    private static AwardProgress Progress(string title, Tally t, int goal, IReadOnlyList<AwardItem> all) =>
        new(title, null, all.Count(i => t.Worked.Contains(i.Key)), all.Count(i => t.Confirmed.Contains(i.Key)), goal, all.Count,
            all.Where(i => !t.Worked.Contains(i.Key)).ToList(),
            all.Where(i => t.Worked.Contains(i.Key) && !t.Confirmed.Contains(i.Key)).ToList());

    private sealed class Tally
    {
        public HashSet<string> Worked { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Confirmed { get; } = new(StringComparer.Ordinal);

        public void Add(string key, bool confirmed)
        {
            Worked.Add(key);
            if (confirmed) Confirmed.Add(key);
        }
    }
}
