// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Secrets;

/// <summary>A credential store that can tell "nothing is stored under that name" from "the store could not be read".</summary>
public interface ICheckedSecretStore : ISecretStore
{
    /// <summary>
    /// Reads a secret. True with the value, or with null when nothing is stored under <paramref name="name"/>; false when
    /// the store could not answer (no keyring running, a timeout, the helper program missing).
    /// </summary>
    bool TryGet(string name, out string? value);
}
