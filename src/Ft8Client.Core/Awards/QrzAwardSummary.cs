// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Awards;

/// <summary>Progress toward every QRZ.com operating award, from <see cref="QrzAwardBuilder"/>.</summary>
/// <param name="DxWorld">DX World Award: 100 DXCC entities.</param>
/// <param name="GridSquared">Grid Squared Award: 100 four-character grid squares, any band.</param>
/// <param name="UnitedStates">United States Award: the 50 states, the District of Columbia counted as Maryland.</param>
/// <param name="Counties">United States Counties Award: 100 counties, endorsements to 3000.</param>
/// <param name="Continents">World Continents Award: the six continents.</param>
/// <param name="MasterOfRadio">Master of Radio Communications, one per continent.</param>
/// <param name="UnHq">The United Nations HQ (4U1UN) bonus contact.</param>
/// <param name="ItuHq">The ITU HQ (4U1ITU) bonus contact.</param>
/// <param name="ThirtyYears">30 Years of QRZ: 30 contacts confirmed in both stations' QRZ Logbooks.</param>
/// <param name="Friendship">World Radio Friendship Award: 25 contacts confirmed in both stations' QRZ Logbooks.</param>
/// <param name="TwelveDays">12 Days of QRZ: the edition running now, or the last one.</param>
/// <param name="Usa250">250th Anniversary of the United States: 250 stations in the US entities in 2026; null once it is long over.</param>
/// <param name="QrzConfirmations">Contacts the QRZ Logbook confirms; zero when the log has none (no QRZ logbook sync).</param>
public sealed record QrzAwardSummary(AwardProgress DxWorld, AwardProgress GridSquared, AwardProgress UnitedStates, CountyProgress Counties,
                                     AwardProgress Continents, IReadOnlyList<MrcRegion> MasterOfRadio, AwardItemStatus UnHq, AwardItemStatus ItuHq,
                                     AwardProgress ThirtyYears, AwardProgress Friendship, TwelveDaysProgress TwelveDays, AwardProgress? Usa250,
                                     int QrzConfirmations);
