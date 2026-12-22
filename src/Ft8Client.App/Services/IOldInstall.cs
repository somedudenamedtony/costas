// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.Services;

/// <summary>
/// Another Costas install on this computer whose menu entries or shortcuts open an old version that does not update with
/// this one. The update bar offers to remove it (<see cref="UpdateService.OldCopy"/>).
/// </summary>
public interface IOldInstall
{
    /// <summary>The bar's sentence: what the old copy is, where, and why it matters.</summary>
    string Notice { get; }

    /// <summary>The Remove old copy button's tooltip: what removing does and what the system asks for.</summary>
    string RemoveTip { get; }

    /// <summary>Shown while the removal runs (waiting for the system's password or administrator prompt).</summary>
    string Removing { get; }

    /// <summary>Removes the old copy. Returns null when it is gone, or what went wrong. The log and settings are kept.</summary>
    Task<string?> RemoveAsync();
}
