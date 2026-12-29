// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Awards;

/// <summary>One edition of QRZ's 12 Days of QRZ: confirmed contacts on 12 different UTC days of a winter season.</summary>
/// <param name="Edition">The edition's year, as QRZ names it: the 2026 edition runs from December 2026 to February 2027.</param>
/// <param name="StartUtc">The first moment of the season, 1 December 00:00 UTC.</param>
/// <param name="EndUtc">The moment after the season ends, 1 March 00:00 UTC.</param>
/// <param name="WorkedDays">Distinct UTC days in the season with a contact.</param>
/// <param name="ConfirmedDays">Distinct UTC days in the season with a confirmed contact.</param>
/// <param name="InSeason">True while the season runs; false for an edition that has ended.</param>
public sealed record TwelveDaysProgress(int Edition, DateTime StartUtc, DateTime EndUtc, int WorkedDays, int ConfirmedDays, bool InSeason)
{
    /// <summary>True when 12 days are confirmed.</summary>
    public bool Reached => ConfirmedDays >= QrzAwardBuilder.TwelveDaysGoal;

    /// <summary>Each day worked but not confirmed, in order.</summary>
    public IReadOnlyList<AwardItem> Unconfirmed { get; init; } = [];

    /// <summary>Each day confirmed, in order.</summary>
    public IReadOnlyList<AwardItem> ConfirmedItems { get; init; } = [];
}
