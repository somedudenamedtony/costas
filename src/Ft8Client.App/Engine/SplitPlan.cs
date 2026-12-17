// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.Engine;

/// <summary>
/// How an FT8 or FT4 message goes out split. The radio's transmit dial is moved by a multiple of 500 Hz so the audio
/// stays between 1500 and 2000 Hz, where a radio's transmit filter is flat; the RF frequency (dial plus audio) is the
/// same as without split, so the band-edge check made at the receive dial still holds.
/// </summary>
/// <param name="DialHz">The receive dial the message was prepared at.</param>
/// <param name="ShiftHz">The transmit dial less the receive dial.</param>
/// <param name="Rig">True to transmit on the radio's second VFO (Rig); false to move the dial while transmitting (Fake It).</param>
internal readonly record struct SplitPlan(long DialHz, int ShiftHz, bool Rig)
{
    /// <summary>Where the transmit dial goes.</summary>
    public long TxDialHz => DialHz + ShiftHz;

    /// <summary>The dial shift for an audio offset, as WSJT-X works it out: the audio then lies in 1500 to 1999 Hz.</summary>
    public static int ShiftFor(int offsetHz) => offsetHz / 500 * 500 - 1500;
}
