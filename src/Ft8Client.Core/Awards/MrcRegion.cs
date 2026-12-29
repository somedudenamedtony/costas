// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Awards;

/// <summary>
/// One QRZ Master of Radio Communications award: credits on one continent, where a credit is one DXCC entity of that
/// continent on one band.
/// </summary>
/// <param name="Continent">Two-letter continent: AF, AS, EU, NA, OC, SA.</param>
/// <param name="Worked">Entity-and-band credits worked.</param>
/// <param name="Confirmed">Entity-and-band credits confirmed.</param>
/// <param name="Goal">Credits the award needs.</param>
public sealed record MrcRegion(string Continent, int Worked, int Confirmed, int Goal)
{
    /// <summary>True when enough credits are confirmed.</summary>
    public bool Reached => Confirmed >= Goal;

    /// <summary>Each entity-and-band credit worked on this continent, by entity name then band order.</summary>
    public IReadOnlyList<MrcCredit> Credits { get; init; } = [];

    /// <summary>The continent's entities with no contact on any band, by name.</summary>
    public IReadOnlyList<AwardItem> NotWorked { get; init; } = [];
}
