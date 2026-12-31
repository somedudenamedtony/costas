// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.Engine;

/// <summary>Holds a prepared transmission back while the decodes that may change it are still running.</summary>
/// <param name="UntilUtc">When to give up waiting and key the radio with the prepared message.</param>
/// <param name="PttLead">PTT lead before the audio when it then starts.</param>
/// <param name="AlignToUtc">
/// When set, a transmission keyed after the hold keeps its place in the slot as if it had started then (the Tx start),
/// leaving out the part already past (FT2, whose hold runs past the point where a whole message would still fit).
/// </param>
public sealed record TxHold(DateTime UntilUtc, TimeSpan PttLead, DateTime? AlignToUtc = null);
