// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.Remote;

/// <summary>
/// A row of Pinned on the phone (issue #259): a station pinned at the top of the call list whatever it is doing, with
/// Call (or Call when free while it is busy) and the filled pin that unpins it, as on the Operate view.
/// </summary>
/// <param name="Call">Its call.</param>
/// <param name="Where">Place and distance.</param>
/// <param name="Need">Need tag (or contest tag), or blank.</param>
/// <param name="Status">What it is doing now, or why it cannot be called now ("Went quiet 3 minutes ago").</param>
/// <param name="Db">SNR at my station.</param>
/// <param name="LastHeard">"45 seconds ago".</param>
/// <param name="Button">"Call", "Answer" for a station calling me, or blank when only Call when free is offered (with busy stations
/// callable, issue #342, it is offered beside Call when free).</param>
/// <param name="CanMarkFree">True when Call when free is offered: busy or briefly quiet, as on a Watching row.</param>
/// <param name="CallWhenFree">True when it is marked to be called once its current contact is over.</param>
public sealed record RemotePinned(string Call, string Where, string Need, string Status, string Db, string LastHeard, string Button,
                                  bool CanMarkFree, bool CallWhenFree)
{
    /// <summary>Other stations calling this one right now, "3 calling", or blank.</summary>
    public string Calling { get; init; } = string.Empty;

    /// <summary>True while I am in a contact with it, so the row is marked as on the desk.</summary>
    public bool InContact { get; init; }

    /// <summary>
    /// Queue beside Call during a contact (owner request 2026-12-29), as on a Next in line row: blank when not offered,
    /// "next" when Queue shows, "queued" once it is queued (Queued takes it off).
    /// </summary>
    public string Next { get; init; } = string.Empty;
}
