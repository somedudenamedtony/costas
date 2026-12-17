// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Contacts;

/// <summary>How a slotted contact attempt was initiated, independent of its exchange protocol.</summary>
public enum ContactAttemptSource
{
    /// <summary>An operator selected a station outside a classified list.</summary>
    Manual,
    /// <summary>An operator selected a station present in the ranked list.</summary>
    Ranked,
    /// <summary>An operator selected a station present in the worked list.</summary>
    Repeat,
    /// <summary>An operator selected a raw decode.</summary>
    Raw,
    /// <summary>An operator initiated a contact through remote control.</summary>
    Remote,
    /// <summary>Auto-call chose a station.</summary>
    AutoCall,
    /// <summary>Call when free chose a station.</summary>
    CallWhenFree,
    /// <summary>The operator initiated a CQ.</summary>
    Cq,
    /// <summary>The sequencer answered a caller.</summary>
    Answer,
    /// <summary>The sequencer answered a queued caller.</summary>
    AnswerAfter,
    /// <summary>The operator resumed a prior contact segment.</summary>
    Resumed,
}
