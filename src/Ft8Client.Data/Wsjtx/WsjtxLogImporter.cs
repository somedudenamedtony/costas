// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Geo;
using Ft8Client.Data.Adif;
using Ft8Client.Data.Log;

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// Brings WSJT-X's log (<c>wsjtx_log.adi</c>) into the Costas log through the usual duplicate rule. Contacts are marked
/// as from WSJT-X (<see cref="QsoSource.Wsjtx"/>), so they are never sent to LoTW, and a contact the operator deletes
/// afterwards is not brought back by moving in again. WSJT-X's file is only read.
/// </summary>
public static class WsjtxLogImporter
{
    /// <summary>Imports the log at <paramref name="path"/>. I/O errors propagate.</summary>
    public static AdifImportResult Import(QsoRepository repo, string path, string profileId, string stationCallsign, CountryFile countries)
    {
        ArgumentNullException.ThrowIfNull(repo);
        var skipped = 0;
        var rows = new List<QsoRecord>();
        foreach (var r in AdifReader.Read(AdifFile.ReadText(path)))
        {
            var q = AdifMapper.ToQso(r, profileId, stationCallsign, QsoSource.Wsjtx, countries);
            if (q is null) skipped++;
            else rows.Add(q);
        }
        var (inserted, merged) = repo.UpsertMany(rows);
        return new AdifImportResult(inserted, merged, skipped);
    }
}
