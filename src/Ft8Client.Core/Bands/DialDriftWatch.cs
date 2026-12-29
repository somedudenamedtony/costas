// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Bands;

/// <summary>
/// Notices when the radio's dial has settled off the band's usual FT8, FT4 or WSPR frequency (a knob nudged, a radio
/// that drifted), so the screen can offer to tune back. It only reports: the radio is the source of truth, and
/// nothing here ever retunes it.
/// </summary>
/// <remarks>
/// Quiet on purpose when the move is not news: a dial still moving (the operator turning the knob), a frequency the
/// operator picked in Costas (typed, saved, Go to), a dial outside the band (the off-band warning covers that), PSK and
/// RTTY (whose operators tune the dial to each station), and a dial the operator dismissed until it moves again.
/// </remarks>
public sealed class DialDriftWatch
{
    /// <summary>How long the dial must stay on one off frequency before it is reported, unless the watch is given another.</summary>
    public static readonly TimeSpan DefaultSettle = TimeSpan.FromSeconds(3);

    /// <summary>Creates a watch.</summary>
    /// <param name="settle">How long the dial must stay put off frequency before it is reported; null for <see cref="DefaultSettle"/>.</param>
    public DialDriftWatch(TimeSpan? settle = null) => Settle = settle ?? DefaultSettle;

    /// <summary>How long the dial must stay on one off frequency before it is reported.</summary>
    public TimeSpan Settle { get; }

    private long _seenHz;
    private DateTime _seenSinceUtc;
    private long? _dismissedHz;

    /// <summary>
    /// Takes the latest reading and says whether the dial is off the usual frequency now, or null when it is not (or is
    /// not worth saying). Call it whenever the dial is read and on a timer, so a settled dial is reported on time.
    /// </summary>
    /// <param name="table">The frequency table with the usual dial per band and mode.</param>
    /// <param name="band">The band Costas is on (ADIF, e.g. <c>20m</c>).</param>
    /// <param name="mode">The mode Costas is in.</param>
    /// <param name="dialHz">The radio's dial; 0 or less when no radio has reported one.</param>
    /// <param name="chosenHz">A frequency the operator tuned to in Costas on purpose, or null.</param>
    /// <param name="nowUtc">The time now.</param>
    public DialDrift? Update(FrequencyTable table, string band, Mode mode, long dialHz, long? chosenHz, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (dialHz != _seenHz)
        {
            _seenHz = dialHz;
            _seenSinceUtc = nowUtc;
            if (_dismissedHz != dialHz) _dismissedHz = null;
        }
        if (dialHz <= 0 || !ModeInfo.HasSlots(mode)) return null;
        if (table.Find(band, mode) is not { } usual || usual.DialHz == dialHz) return null;
        if (!string.Equals(BandPlan.BandOf(dialHz), usual.Band, StringComparison.OrdinalIgnoreCase)) return null;
        if (chosenHz == dialHz || _dismissedHz == dialHz) return null;
        if (nowUtc - _seenSinceUtc < Settle) return null;
        return new DialDrift(usual, dialHz);
    }

    /// <summary>Stops reporting this dial until the radio moves off it.</summary>
    /// <param name="dialHz">The dial the operator dismissed the notice on.</param>
    public void Dismiss(long dialHz) => _dismissedHz = dialHz;
}
