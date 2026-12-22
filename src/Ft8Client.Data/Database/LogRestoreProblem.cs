// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Database;

/// <summary>Why a backup copy cannot be restored.</summary>
public enum LogRestoreProblem
{
    /// <summary>The copy can be restored.</summary>
    None,

    /// <summary>The file is gone.</summary>
    Missing,

    /// <summary>SQLite cannot read it, or its integrity check fails.</summary>
    Damaged,

    /// <summary>It is a database, but not a Costas log.</summary>
    NotALog,

    /// <summary>A newer Costas wrote it; this version does not know its layout.</summary>
    NewerVersion,

    /// <summary>The files could not be moved (in use, permissions, disk full).</summary>
    CouldNotSwap,
}
