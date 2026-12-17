// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>What an <c>ALL.TXT</c> import did.</summary>
/// <param name="Files">Each file read, in the order read.</param>
/// <param name="Completed">False when the import was stopped before the end; it carries on from there next time.</param>
public sealed record AllTxtImportResult(IReadOnlyList<AllTxtFileResult> Files, bool Completed)
{
    /// <summary>Lines added to the journal.</summary>
    public long Imported => Files.Sum(f => f.Imported);

    /// <summary>Lines for other modes, left out.</summary>
    public long OtherModes => Files.Sum(f => f.OtherModes);

    /// <summary>Lines not understood, left out.</summary>
    public long NotUnderstood => Files.Sum(f => f.NotUnderstood);
}
