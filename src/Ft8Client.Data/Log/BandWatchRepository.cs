// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using Dapper;
using Ft8Client.Core.History;
using Ft8Client.Data.Database;

namespace Ft8Client.Data.Log;

/// <summary>
/// Which bands the operator listened on, by UTC day and hour: one row per day, hour, band and mode, counting the receive
/// slots decoded there. Kept for <see cref="Retention"/>. Real receive only: the caller must not record simulation or replay.
/// </summary>
public sealed class BandWatchRepository(SqliteDatabase db)
{
    /// <summary>How long rows are kept.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(731);

    /// <summary>Counts one decoded receive slot in its UTC hour.</summary>
    /// <param name="slotStartUtc">When the slot started, UTC.</param>
    /// <param name="band">ADIF band; stored lower case.</param>
    /// <param name="mode">Mode name ("FT8").</param>
    public void AddSlot(DateTime slotStartUtc, string band, string mode)
    {
        var utc = slotStartUtc.Kind == DateTimeKind.Local ? slotStartUtc.ToUniversalTime() : slotStartUtc;
        using var c = db.Open();
        c.Execute("""
                  INSERT INTO band_watch (day_utc, hour, band, mode, slots) VALUES (@day, @hour, @band, @mode, 1)
                  ON CONFLICT (day_utc, hour, band, mode) DO UPDATE SET slots = slots + 1
                  """,
            new { day = Day(DateOnly.FromDateTime(utc)), hour = utc.Hour, band = band.ToLowerInvariant(), mode });
    }

    /// <summary>Every listened hour kept.</summary>
    public IReadOnlyList<ListenedHour> All()
    {
        using var c = db.Open();
        return c.Query<(string Day, long Hour, string Band, string Mode, long Slots)>("SELECT day_utc, hour, band, mode, slots FROM band_watch")
                .Select(r => new ListenedHour(DateOnly.ParseExact(r.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture), (int)r.Hour, r.Band, r.Mode, (int)r.Slots))
                .ToList();
    }

    /// <summary>Deletes days older than <see cref="Retention"/>; returns the rows deleted.</summary>
    /// <param name="nowUtc">Now.</param>
    public int Prune(DateTime nowUtc)
    {
        using var c = db.Open();
        return c.Execute("DELETE FROM band_watch WHERE day_utc < @cut", new { cut = Day(DateOnly.FromDateTime(nowUtc - Retention)) });
    }

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
