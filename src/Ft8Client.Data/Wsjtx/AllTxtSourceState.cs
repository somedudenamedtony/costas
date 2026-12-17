// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>How far an earlier import got through one WSJT-X <c>ALL.TXT</c> file.</summary>
public sealed class AllTxtSourceState
{
    /// <summary>The file's full path.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>A hash of the file's first <see cref="FingerprintLength"/> bytes, to notice a file that was erased and started again.</summary>
    public string Fingerprint { get; set; } = string.Empty;

    /// <summary>How many bytes <see cref="Fingerprint"/> covers.</summary>
    public int FingerprintLength { get; set; }

    /// <summary>Bytes already imported: everything before this offset is in the journal.</summary>
    public long Offset { get; set; }
}
