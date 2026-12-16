// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Geo;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Stations;

namespace Ft8Client.Core.Ranking;

/// <summary>Everything the ranker needs.</summary>
/// <param name="Stations">Stations on the current band and mode.</param>
/// <param name="Log">The log index.</param>
/// <param name="HearsMe">Reception reports, or null when PSK Reporter is unavailable.</param>
/// <param name="Settings">Ranking settings.</param>
/// <param name="MyEntity">My entity, for CQ modifier rules.</param>
/// <param name="Band">Current band.</param>
/// <param name="ModeKey">The mode, as <see cref="Logbook.LogModeKey"/> names it (<c>FT8</c>, <c>PSK31</c>, ...).</param>
/// <param name="NowUtc">Current time.</param>
/// <param name="Countries">Country file, for country CQ modifiers. Optional.</param>
/// <param name="Lotw">Who uploads to LoTW; with only confirmed contacts counting, LoTW users rank ahead. Optional.</param>
/// <param name="Parks">POTA spots and worked parks; an activator at a park not in the log ranks higher. Optional.</param>
/// <param name="Contest">The contest being run, or null for ordinary operating.</param>
/// <param name="Followed">Calls the operator follows (<see cref="FollowList"/>), in the order followed; they are listed
/// in <see cref="RankResult.Following"/> instead of the other lists. Optional.</param>
public sealed record RankInput(IReadOnlyCollection<Station> Stations, LogIndex Log, HearsMe? HearsMe, RankingSettings Settings,
                               EntityMatch? MyEntity, string Band, string ModeKey, DateTime NowUtc, CountryFile? Countries = null, LotwUsers? Lotw = null,
                               Pota.PotaParks? Parks = null, ContestRanking? Contest = null,
                               IReadOnlyList<string>? Followed = null);
