// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.ViewModels;

/// <summary>One daily copy in the Restore list.</summary>
/// <param name="Path">The copy's file.</param>
/// <param name="Day">The UTC day it is named after.</param>
public sealed record BackupCopyChoice(string Path, DateOnly Day)
{
    /// <summary>The day as the list shows it.</summary>
    public string Label => LogRestoreText.Day(Day);

    /// <inheritdoc />
    public override string ToString() => Label;
}
