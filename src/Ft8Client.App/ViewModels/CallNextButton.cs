// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.App.Localization;

namespace Ft8Client.App.ViewModels;

/// <summary>
/// The Queue button beside Call on a Next in line or Repeats row (owner request 2026-12-29). Call still calls (or
/// answers) at once, ending a contact in progress; during a contact Queue puts the station on the queue instead, to be
/// called (or, calling me, answered) when the contact is over, leaving the contact alone. A queued row reads Queued,
/// and clicking it again takes it off.
/// </summary>
public static class CallNextButton
{
    /// <summary>The button's text.</summary>
    /// <param name="queued">The station is queued to be called or answered after this contact.</param>
    public static string Text(bool queued) => queued ? Loc.T("Queued") : Loc.T("Queue");

    /// <summary>The button's tooltip.</summary>
    /// <param name="call">The station's call.</param>
    /// <param name="callingMe">The station is calling me.</param>
    /// <param name="queued">The station is queued to be called or answered after this contact.</param>
    public static string Tip(string call, bool callingMe, bool queued) =>
        queued ? Loc.F("{0} will be called when this contact is over. Click to take it off the queue.", call)
        : callingMe ? Loc.F("Answer {0} when this contact is over. The contact you are in carries on.", call)
        : Loc.F("Call {0} when this contact is over. The contact you are in carries on. If {0} is busy by then, it is called once it is free.", call);
}
