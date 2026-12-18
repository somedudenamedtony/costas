// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text.RegularExpressions;
using Ft8Client.Core.Messages;

namespace Ft8Client.Integrations.Lookup;

/// <summary>Tells US (FCC) amateur callsigns from the rest, to pick callook.info, which only holds FCC licences.</summary>
public static partial class UsCallsign
{
    /// <summary>
    /// True when the home call (the base of <c>K1ABC/P</c> or <c>VE3/K1ABC</c>) has the shape of an FCC amateur call: a K,
    /// N or W prefix, or AA to AL, then one digit and one to three letters. US territories (KP4, KH6, KL7) are FCC calls too.
    /// </summary>
    public static bool IsFcc(string call)
    {
        if (string.IsNullOrWhiteSpace(call)) return false;
        return FccShape().IsMatch(Callsign.BaseCall(call));
    }

    [GeneratedRegex("^(?:[KNW][A-Z]?|A[A-L])[0-9][A-Z]{1,3}$", RegexOptions.CultureInvariant)]
    private static partial Regex FccShape();
}
