// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Database;

/// <summary>What happened to a restore that was waiting when Costas started.</summary>
/// <param name="Restored">True when the copy is now the log.</param>
/// <param name="Problem">Why it was not restored; None when it was.</param>
/// <param name="Contacts">Contacts in the restored log.</param>
/// <param name="KeptAs">Where the log from before the restore was set aside, or null when there was none.</param>
/// <param name="Error">The system's message when files could not be moved.</param>
public sealed record LogRestoreOutcome(bool Restored, LogRestoreProblem Problem, int Contacts, string? KeptAs, string? Error = null);
