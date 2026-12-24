// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core;
using Ft8Client.Core.Ranking;
using Ft8Client.App.Localization;

namespace Ft8Client.App.ViewModels;

/// <summary>One row of Watching.</summary>
/// <param name="r">The ranked station.</param>
/// <param name="nowUtc">Now, for the reason's age.</param>
/// <param name="units">Distance units.</param>
/// <param name="callWhenFree">True when marked to be called once free.</param>
/// <param name="band">The band heard on, for the Why text.</param>
/// <param name="canCall">True when Call shows beside Call when free, so the operator can call it anyway (issue #342).</param>
public sealed class WatchRowViewModel(RankedStation r, DateTime nowUtc, DistanceUnit units, bool callWhenFree = false, string? band = null,
                                     bool canCall = false)
{
    /// <summary>Call.</summary>
    public string Call { get; } = r.Station.Call;

    /// <summary>Place and distance.</summary>
    public string Where { get; } = StationText.Where(r.Station, units);

    /// <summary>The place alone, for the Where column.</summary>
    public string Place { get; } = StationText.Place(r.Station);

    /// <summary>The distance alone, for the Distance column, or empty when not known.</summary>
    public string Distance { get; } = StationText.Distance(r.Station, units);

    /// <summary>Need tag, with the grid for a new grid.</summary>
    public string Why { get; } = StationText.Why(r.Need.Tag, r.Station.Grid, band);

    /// <summary>Need tag colour.</summary>
    public TextKind WhyKind { get; } = StationRowViewModel.KindOf(r.Need.Tag);

    /// <summary>SNR in the station's last few own slots, for the sparkline.</summary>
    public IReadOnlyList<int?> History { get; } = r.Station.SnrHistory;

    /// <summary>The sparkline in words.</summary>
    public string HistoryTip { get; } = StationRowViewModel.HistoryText(r.Station.SnrHistory);

    /// <summary>Why it is not callable, and that it will be called once free when marked.</summary>
    public string Reason { get; } = (r.Reason is null ? string.Empty : StationText.Watch(r.Reason, nowUtc))
        + (callWhenFree ? Loc.T(" · calling when free") : string.Empty);

    /// <summary>True when marked to be called once its current contact is over.</summary>
    public bool CallWhenFree { get; } = callWhenFree;

    /// <summary>True when the row has a Call button too, to call it now even though it is busy or quiet.</summary>
    public bool ShowCall { get; } = canCall;

    /// <summary>The Call button: "Answer" when it is calling me, else "Call".</summary>
    public string CallText { get; } = r.CallingMe ? Loc.T("Answer") : Loc.T("Call");

    /// <summary>The Call button's tooltip.</summary>
    public string CallTip => Loc.F("Call {0} now, without waiting for its contact to end.", Call);

    /// <summary>The mark's button: "Call when free", or "Cancel" once marked.</summary>
    public string CallWhenFreeText => CallWhenFree ? Loc.T("Cancel") : Loc.T("Call when free");

    /// <summary>The mark's tooltip.</summary>
    public string CallWhenFreeTip => CallWhenFree
        ? Loc.F("Costas calls {0} in your next slot once it signs off or calls CQ, unless you are in a contact. Click to cancel.", Call)
        : Loc.F("Call {0} in your next slot once its current contact is over.", Call);
}
