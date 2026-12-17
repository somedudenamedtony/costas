// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Radios;

/// <summary>Why a name cannot name a radio (<see cref="RadioNames.Problem"/>).</summary>
public enum RadioNameProblem
{
    /// <summary>No name was given.</summary>
    Empty,

    /// <summary>Longer than <see cref="RadioNames.MaxLength"/>.</summary>
    TooLong,

    /// <summary>Starts or ends with a space or a dot.</summary>
    Edges,

    /// <summary>Holds a character other than letters, digits, spaces, '-', '_' and '.'.</summary>
    Characters,

    /// <summary>A name Windows keeps for a device (CON, COM1 and so on).</summary>
    Reserved,
}
