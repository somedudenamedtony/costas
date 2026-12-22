// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.History;

/// <summary>One UTC hour in which the operator listened on a band: how many receive slots were decoded there.</summary>
/// <param name="Day">The UTC day.</param>
/// <param name="Hour">The UTC hour, 0 to 23.</param>
/// <param name="Band">ADIF band, lower case ("20m").</param>
/// <param name="Mode">Mode name ("FT8").</param>
/// <param name="Slots">Receive slots decoded in that hour.</param>
public sealed record ListenedHour(DateOnly Day, int Hour, string Band, string Mode, int Slots);
