// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Database;

/// <summary>What a backup copy holds, or why it cannot be restored.</summary>
/// <param name="Problem">None when the copy can be restored.</param>
/// <param name="Contacts">How many contacts it holds (0 when it has a problem).</param>
/// <param name="NewestUtc">Its newest contact, or null when it has none.</param>
public sealed record LogRestoreCheck(LogRestoreProblem Problem, int Contacts, DateTime? NewestUtc)
{
    /// <summary>True when the copy can be restored.</summary>
    public bool Ok => Problem == LogRestoreProblem.None;
}
