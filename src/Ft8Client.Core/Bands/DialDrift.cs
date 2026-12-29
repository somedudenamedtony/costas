// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Bands;

/// <summary>The radio's dial has settled off the band's usual frequency for the mode.</summary>
/// <param name="Usual">The frequency table row whose dial the radio has left.</param>
/// <param name="DialHz">Where the radio's dial is now.</param>
public sealed record DialDrift(FrequencyEntry Usual, long DialHz)
{
    /// <summary>How far the dial is from the usual one: negative below it, positive above it.</summary>
    public long OffsetHz => DialHz - Usual.DialHz;
}
