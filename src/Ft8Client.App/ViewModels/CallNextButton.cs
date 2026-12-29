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
/// The Call button on a Next in line or Repeats row (owner request 2026-12-29): outside a contact it calls (or answers) at
/// once; during a contact it reads Queue and queues the station to be called (or, calling me, answered) when the contact
/// is over, leaving the contact alone. A queued row reads Queued, and clicking it again takes it off. The words are short
/// so the button fits the Call column beside the pin; the tooltip says the rest.
/// </summary>
public static class CallNextButton
{
    /// <summary>The button's text.</summary>
    /// <param name="callingMe">The station is calling me.</param>
    /// <param name="inContact">I am in a contact with another station (FT8 or FT4).</param>
    /// <param name="queued">The station is queued to be called or answered after this contact.</param>
    public static string Text(bool callingMe, bool inContact, bool queued) =>
        !inContact ? (callingMe ? Loc.T("Answer") : Loc.T("Call"))
        : queued ? Loc.T("Queued") : Loc.T("Queue");

    /// <summary>The button's tooltip, or null outside a contact (the button says it all).</summary>
    /// <param name="call">The station's call.</param>
    /// <param name="callingMe">The station is calling me.</param>
    /// <param name="inContact">I am in a contact with another station (FT8 or FT4).</param>
    /// <param name="queued">The station is queued to be called or answered after this contact.</param>
    public static string? Tip(string call, bool callingMe, bool inContact, bool queued) =>
        !inContact ? null
        : queued ? Loc.F("{0} will be called when this contact is over. Click to take it off the queue.", call)
        : callingMe ? Loc.F("Answer {0} when this contact is over. The contact you are in carries on.", call)
        : Loc.F("Call {0} when this contact is over. The contact you are in carries on. If {0} is busy by then, it is called once it is free.", call);
}
