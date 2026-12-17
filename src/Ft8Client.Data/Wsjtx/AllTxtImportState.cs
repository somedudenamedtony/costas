// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// What the <c>ALL.TXT</c> import has done, saved after every batch so an import that is stopped or interrupted carries
/// on where it left off, and a later import only reads what WSJT-X has written since.
/// </summary>
public sealed class AllTxtImportState
{
    /// <summary>Each source file read so far.</summary>
    public List<AllTxtSourceState> Sources { get; set; } = [];

    /// <summary>The length of each journal file the import writes, by file name, when the state was saved.</summary>
    public Dictionary<string, long> Outputs { get; set; } = [];
}
