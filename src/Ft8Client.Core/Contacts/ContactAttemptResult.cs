// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Contacts;

/// <summary>A terminal contact attempt; contains no station identity, message, frequency or exact timestamp.</summary>
/// <param name="Source">The initiating workflow.</param>
/// <param name="Flow">Exchange protocol.</param>
/// <param name="Outcome">How sequencing ended.</param>
/// <param name="Logged">Whether the engine requested a log entry, not whether the database write succeeded.</param>
/// <param name="Transmitted">Whether at least one transmission actually started during this attempt.</param>
/// <param name="Elapsed">Time in this attempt, including any wait for the first transmission.</param>
/// <param name="Interruption">Observed transmit interruption category, if any.</param>
public sealed record ContactAttemptResult(ContactAttemptSource Source, ContactFlow Flow, ContactOutcome Outcome,
    bool Logged, bool Transmitted, TimeSpan Elapsed, ContactAttemptInterruption Interruption = ContactAttemptInterruption.None);
