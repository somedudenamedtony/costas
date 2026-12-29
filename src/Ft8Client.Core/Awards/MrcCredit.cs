// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Awards;

/// <summary>One Master of Radio Communications credit: a DXCC entity worked on one band.</summary>
/// <param name="EntityKey">Country-file entity key.</param>
/// <param name="EntityName">The entity's name.</param>
/// <param name="Band">ADIF band, e.g. <c>20m</c>.</param>
/// <param name="Confirmed">True when QRZ credits it (a QRZ Logbook or LoTW confirmation).</param>
public sealed record MrcCredit(string EntityKey, string EntityName, string Band, bool Confirmed);
