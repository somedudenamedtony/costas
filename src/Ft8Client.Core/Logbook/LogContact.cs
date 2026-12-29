// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Logbook;

/// <summary>The parts of a logged contact that need tiers and band statistics use.</summary>
/// <param name="Call">DX callsign, upper case.</param>
/// <param name="Band">ADIF band, e.g. <c>20m</c>.</param>
/// <param name="ModeKey">The mode key from <see cref="LogModeKey"/>: <c>FT8</c>, <c>FT4</c>, <c>PSK31</c>, <c>PSK63</c>, <c>RTTY</c>, or the ADIF mode for other modes.</param>
/// <param name="Grid">DX grid, if logged.</param>
/// <param name="EntityKey">Country-file entity key, if known.</param>
/// <param name="Region">US state or Canadian province, if logged.</param>
/// <param name="Confirmed">True when any confirmation field says so.</param>
/// <param name="DateUtc">Time on, UTC.</param>
/// <param name="LotwConfirmed">True when LoTW confirms it (the confirmation DXCC and WAS credit).</param>
/// <param name="QrzConfirmed">True when the QRZ Logbook confirms it (<c>APP_QRZLOG_STATUS</c> C): what QRZ's own awards credit.</param>
/// <param name="County">US county as ADIF <c>CNTY</c> gives it ("MT,Gallatin"), if logged.</param>
public sealed record LogContact(string Call, string Band, string ModeKey, string? Grid, string? EntityKey, string? Region, bool Confirmed, DateTime DateUtc,
                                bool LotwConfirmed = false, bool QrzConfirmed = false, string? County = null);
