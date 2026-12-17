// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>What importing one <c>ALL.TXT</c> file did.</summary>
/// <param name="Path">The file.</param>
/// <param name="Imported">FT8 and FT4 lines added to the journal.</param>
/// <param name="OtherModes">Lines for other modes (JT65, Q65, MSK144, SuperFox and so on), left out.</param>
/// <param name="NotUnderstood">Lines in a layout Costas does not read (older WSJT-X versions), left out.</param>
public sealed record AllTxtFileResult(string Path, long Imported, long OtherModes, long NotUnderstood)
{
    /// <summary>True when nothing in the file could be read: its layout is not supported.</summary>
    public bool Unsupported => NotUnderstood > 0 && Imported == 0 && OtherModes == 0;
}
