// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Contacts;

/// <summary>Telemetry-only interruption category; the contact engine still applies its normal abandonment rules.</summary>
public enum ContactAttemptInterruption
{
    /// <summary>No additional interruption category was observed.</summary>
    None,
    /// <summary>The transmit guard refused transmission.</summary>
    GuardRefused,
    /// <summary>A transmit fault interrupted the attempt.</summary>
    TxFault,
    /// <summary>
    /// A new call, answer or resumed contact replaced the attempt before it ended (the operator clicked another station,
    /// or the sequencer moved on to a caller). Counted apart from an operator's Abandon.
    /// </summary>
    Replaced,
}
