// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Awards;

/// <summary>QRZ United States Counties Award progress.</summary>
/// <param name="Worked">Distinct counties worked.</param>
/// <param name="Confirmed">Distinct counties confirmed.</param>
/// <param name="Goal">The next step: 100 for the award, then the next endorsement (250 up to 3000).</param>
/// <param name="UsContactsWithoutCounty">Contacts with the United States, Alaska or Hawaii that have no county logged, so cannot count.</param>
public sealed record CountyProgress(int Worked, int Confirmed, int Goal, int UsContactsWithoutCounty)
{
    /// <summary>True when the basic award (100 counties) is confirmed.</summary>
    public bool Reached => Confirmed >= QrzAwardBuilder.CountyGoals[0];

    /// <summary>Each county worked but not confirmed, in order.</summary>
    public IReadOnlyList<AwardItem> Unconfirmed { get; init; } = [];

    /// <summary>Each county confirmed, in order.</summary>
    public IReadOnlyList<AwardItem> ConfirmedItems { get; init; } = [];
}
