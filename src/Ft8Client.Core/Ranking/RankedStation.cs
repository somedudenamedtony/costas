// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Logbook;
using Ft8Client.Core.Stations;

namespace Ft8Client.Core.Ranking;

/// <summary>A station with everything the line needs to show it.</summary>
/// <param name="Station">The station.</param>
/// <param name="Need">Need tag and tier.</param>
/// <param name="Hears">Whether it hears me.</param>
/// <param name="Chance">Chance of an answer.</param>
/// <param name="Callable">True if it can be called now.</param>
/// <param name="Reason">Why it is not callable, for Watching.</param>
public sealed record RankedStation(Station Station, NeedResult Need, HearsYou Hears, Chance Chance, bool Callable, WatchReason? Reason)
{
    /// <summary>True when the station is calling me.</summary>
    public bool CallingMe => Station.State == StationState.CallingMe;

    /// <summary>
    /// True when the station called me in its latest own slot. Such a station leads Next in line and Repeats (owner
    /// request 2026-12-29), and keeps its place there through the full decode's merge (<see cref="LineMerge"/>).
    /// </summary>
    public bool CallingMeNow => CallingMe && Station.HeardInLastOwnSlot;

    /// <summary>True when the station uploaded to LoTW within the last year.</summary>
    public bool UsesLotw { get; init; }

    /// <summary>True when a POTA spot puts the station at a park that is not in the log.</summary>
    public bool NewPark { get; init; }

    /// <summary>While a contest runs: <c>New mult · FN</c>, <c>Dupe</c>, or null.</summary>
    public string? ContestTag { get; init; }

    /// <summary>While a contest runs: true when the station was already worked in it on this band.</summary>
    public bool ContestDupe { get; init; }
}
