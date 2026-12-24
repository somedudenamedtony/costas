// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using CommunityToolkit.Mvvm.ComponentModel;
using Ft8Client.App.Localization;
using Ft8Client.Core;
using Ft8Client.Core.Messages;
using Ft8Client.Core.Ranking;

namespace Ft8Client.App.ViewModels;

/// <summary>
/// One row of Pinned (issue #259): a station the operator pinned at the top of the call list whatever it is doing, with
/// Call, Call when free and the filled pin that unpins it on the row.
/// </summary>
public sealed partial class FollowRowViewModel : ObservableObject
{
    /// <summary>Creates the row.</summary>
    /// <param name="r">The ranked station.</param>
    /// <param name="nowUtc">Now, for "went quiet 3 minutes ago".</param>
    /// <param name="units">Distance unit.</param>
    /// <param name="callWhenFree">True when it is marked to be called once its current contact is over.</param>
    /// <param name="keptOnly">True when it is listed only because it is followed (silent past the usual time); it then
    /// cannot be marked "call when free".</param>
    /// <param name="band">The band heard on, for the Why text.</param>
    /// <param name="pileup">Who is calling it now, from my own decodes, or null.</param>
    /// <param name="inContact">The call I am in a contact with, or null.</param>
    /// <param name="callBusy">True when Call also shows beside Call when free on a busy or quiet station (issue #342).</param>
    public FollowRowViewModel(RankedStation r, DateTime nowUtc, DistanceUnit units, bool callWhenFree = false, bool keptOnly = false,
                              string? band = null, Core.Pileups.Pileup? pileup = null, string? inContact = null, bool callBusy = false)
    {
        Call = r.Station.Call;
        Where = StationText.Where(r.Station, units);
        Place = StationText.Place(r.Station);
        Distance = StationText.Distance(r.Station, units);
        Why = r.ContestTag ?? StationText.Why(r.Need.Tag, r.Station.Grid, band);
        WhyKind = r.ContestDupe ? TextKind.Secondary : r.ContestTag is not null ? TextKind.Success : StationRowViewModel.KindOf(r.Need.Tag);
        History = r.Station.SnrHistory;
        HistoryTip = StationRowViewModel.HistoryText(r.Station.SnrHistory);
        Db = Report.Format(r.Station.LastSnr);
        _heardEndUtc = r.Station.LastHeardEndUtc;
        Refresh(nowUtc);
        Callable = r.Callable;
        CallWhenFree = callWhenFree;
        CanMarkFree = !r.Callable && !keptOnly;
        ShowCall = !CanMarkFree || callBusy;
        IsInContact = inContact is not null && Callsign.EqualsCall(Call, inContact);
        var status = r.Callable || r.Reason is null ? StationText.DoingNow(r.Station) : StationText.Watch(r.Reason, nowUtc);
        Status = callWhenFree && CanMarkFree ? status + Loc.T(" · calling when free") : status;
        Callers = Core.Pileups.PileupText.RowBadge(pileup);
        CallersTip = Core.Pileups.PileupText.RowTip(pileup);
        CallText = r.CallingMe ? Loc.T("Answer") : Loc.T("Call");
    }

    private readonly DateTime _heardEndUtc;

    /// <summary>Call.</summary>
    public string Call { get; }

    /// <summary>When it was last heard ("2 minutes ago"), in the Last heard column as on the other lists.</summary>
    [ObservableProperty]
    public partial string LastHeard { get; private set; } = string.Empty;

    /// <summary>Brings <see cref="LastHeard"/> up to date (timer).</summary>
    /// <param name="nowUtc">Now.</param>
    public void Refresh(DateTime nowUtc) => LastHeard = StationText.Ago(nowUtc - _heardEndUtc);

    /// <summary>Place and distance.</summary>
    public string Where { get; }

    /// <summary>The place alone.</summary>
    public string Place { get; }

    /// <summary>The distance alone, or empty when not known.</summary>
    public string Distance { get; }

    /// <summary>Need tag (or contest tag).</summary>
    public string Why { get; }

    /// <summary>Need tag colour.</summary>
    public TextKind WhyKind { get; }

    /// <summary>SNR in the station's last few own slots, for the sparkline.</summary>
    public IReadOnlyList<int?> History { get; }

    /// <summary>The sparkline in words.</summary>
    public string HistoryTip { get; }

    /// <summary>Latest report, such as <c>-12</c>.</summary>
    public string Db { get; }

    /// <summary>What it is doing now, or why it cannot be called now (<c>In a contact with EA5HVK</c>, <c>Went quiet 3 minutes ago</c>).</summary>
    public string Status { get; }

    /// <summary>True when it can be called now; Call is then the row's main button.</summary>
    public bool Callable { get; }

    /// <summary>True when the station is in a contact with me now.</summary>
    public bool IsInContact { get; }

    /// <summary>True when it is marked to be called once its current contact is over.</summary>
    public bool CallWhenFree { get; }

    /// <summary>True when Call when free is offered: busy or briefly quiet, as on a Watching row.</summary>
    public bool CanMarkFree { get; }

    /// <summary>
    /// True when Call is offered: instead of Call when free, or beside it when the operator may call busy stations.
    /// </summary>
    public bool ShowCall { get; }

    /// <summary>The Call button's text: Call, or Answer for a station calling me.</summary>
    public string CallText { get; }

    /// <summary>The mark's button: "Call when free", or "Cancel" once marked.</summary>
    public string CallWhenFreeText => CallWhenFree ? Loc.T("Cancel") : Loc.T("Call when free");

    /// <summary>The mark's tooltip.</summary>
    public string CallWhenFreeTip => CallWhenFree
        ? Loc.F("Costas calls {0} in your next slot once it signs off or calls CQ, unless you are in a contact. Click to cancel.", Call)
        : Loc.F("Call {0} in your next slot once its current contact is over.", Call);

    /// <summary>The amber "3 calling" tag, or empty.</summary>
    public string Callers { get; }

    /// <summary>Who is calling it.</summary>
    public string CallersTip { get; }

    /// <summary>The callers tag is shown.</summary>
    public bool HasCallers => Callers.Length > 0;

    /// <summary>The filled pin's tooltip and accessible name: clicking it unpins the station.</summary>
    public string UnfollowTip => Loc.F("Unpin {0}", Call);
}
