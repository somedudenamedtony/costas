// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Integrations.Eqsl;

/// <summary>
/// An eQSL failure whose message is safe to show the operator: it never holds credentials. <paramref name="loginRefused"/>
/// is true when eQSL refused the account itself (username, password or QTH nickname), which retrying cannot fix.
/// </summary>
public sealed class EqslException(string message, bool loginRefused = false) : InvalidOperationException(message)
{
    /// <summary>True when eQSL refused the username, password or QTH nickname.</summary>
    public bool LoginRefused { get; } = loginRefused;
}
