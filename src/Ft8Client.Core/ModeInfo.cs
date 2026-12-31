// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Ft2;
using Ft8Client.Core.Wspr;

namespace Ft8Client.Core;

/// <summary>
/// Protocol constants per mode. FT8 and FT4 values are from the QEX FT4/FT8 paper and the WSJT-X source; FT2 is in
/// docs/12-ft2.md, the keyboard modes in docs/09-keyboard-modes.md and WSPR in docs/10-wspr.md. The slot and transmit
/// timing helpers are for the modes with slots (FT8, FT4, FT2, WSPR) and throw for the others; the <c>jt9</c> helpers are
/// for FT8, FT4 and FT2 only and throw for the rest, so FT8 code can never silently treat PSK, RTTY or WSPR as FT4.
/// </summary>
public static class ModeInfo
{
    /// <summary>Sample rate the decoder expects.</summary>
    public const int DecoderSampleRate = 12_000;

    /// <summary>
    /// The modes an operator can pick today. <see cref="TryParse"/> accepts only these, so settings, the remote and the
    /// frequency table cannot switch to a mode whose receive is not built yet. PSK31, PSK63 and RTTY receive only so far; WSPR receives (docs/10-wspr.md W1) and does not transmit yet.
    /// </summary>
    public static IReadOnlyList<Mode> Operable { get; } = [Mode.Ft8, Mode.Ft4, Mode.Ft2, Mode.Psk31, Mode.Psk63, Mode.Rtty, Mode.Wspr];

    /// <summary>
    /// True for the modes that run the FT8/FT4 pipeline (<c>jt9</c>, the contact engine, the early pass): FT8, FT4 and
    /// FT2. WSPR has slots but is not slotted in this sense; use <see cref="HasSlots"/> for "runs in time slots".
    /// </summary>
    public static bool IsSlotted(Mode mode) => mode is Mode.Ft8 or Mode.Ft4 or Mode.Ft2;

    /// <summary>True for the keyboard modes, which run continuously: PSK31, PSK63 and RTTY.</summary>
    public static bool IsKeyboard(Mode mode) => mode is Mode.Psk31 or Mode.Psk63 or Mode.Rtty;

    /// <summary>True for WSPR.</summary>
    public static bool IsWspr(Mode mode) => mode is Mode.Wspr;

    /// <summary>True for the modes that run in fixed time slots: FT8, FT4, FT2 and WSPR.</summary>
    public static bool HasSlots(Mode mode) => mode is Mode.Ft8 or Mode.Ft4 or Mode.Ft2 or Mode.Wspr;

    /// <summary>
    /// True for the modes where a DXpedition's Fox/Hound is recognised and worked the Hound way: FT8 and FT4. FT2 has
    /// no Hound procedure the open FT2 programs agree on (WS turns Hound off in FT2), so an FT2 station is always
    /// worked the ordinary way.
    /// </summary>
    public static bool HasFoxHound(Mode mode) => mode is Mode.Ft8 or Mode.Ft4;

    /// <summary>Slot length in milliseconds.</summary>
    public static int SlotMilliseconds(Mode mode) => mode switch
    {
        Mode.Ft8 => 15_000,
        Mode.Ft4 => 7_500,
        Mode.Ft2 => Ft2Timing.SlotMilliseconds,
        Mode.Wspr => WsprTiming.SlotMilliseconds,
        _ => throw NoSlots(mode),
    };

    /// <summary>Slot length as a time span.</summary>
    public static TimeSpan SlotLength(Mode mode) => TimeSpan.FromMilliseconds(SlotMilliseconds(mode));

    /// <summary>
    /// Number of 12 kHz samples handed to <c>jt9</c> per slot. FT8 uses the full 15 s (180,000).
    /// FT4 uses 72,576 samples (21 × 3456, 6.048 s), the length WSJT-X writes for FT4 slots. FT2 is decoded as FT4
    /// from audio stretched to twice its length, so <c>jt9</c> gets the same 72,576 (<see cref="Ft2Stretch"/>).
    /// </summary>
    public static int DecoderSamples(Mode mode) => Slotted(mode) == Mode.Ft8 ? 180_000 : 72_576;

    /// <summary>
    /// Number of 12 kHz samples the slot recorder returns per slot: the decoder length for FT8 and FT4, 3.124 s for FT2
    /// (a 0.1 s lead and the 3.024 s the decoder reads, <see cref="Ft2Timing.RecordSamples"/>), and the whole 120 s for
    /// WSPR (what <c>wsprd</c> is given).
    /// </summary>
    public static int RecordSamples(Mode mode) => mode switch
    {
        Mode.Wspr => WsprTiming.RecordSamples,
        Mode.Ft2 => Ft2Timing.RecordSamples,
        _ => DecoderSamples(mode),
    };

    /// <summary>
    /// Separator character between the frequency and the message: what <c>jt9</c> prints for FT8 (<c>~</c>) and FT4
    /// (<c>+</c>), and <c>*</c> for FT2, as WS prints and sends over UDP.
    /// </summary>
    public static char Separator(Mode mode) => Slotted(mode) switch
    {
        Mode.Ft8 => '~',
        Mode.Ft2 => '*',
        _ => '+',
    };

    /// <summary>Delay from slot start to the start of transmit audio, in milliseconds.</summary>
    public static int TxStartMilliseconds(Mode mode) => mode switch
    {
        Mode.Ft8 or Mode.Ft4 => 500,
        Mode.Ft2 => Ft2Timing.TxStartMilliseconds,
        Mode.Wspr => WsprTiming.TxStartMilliseconds,
        _ => throw NoSlots(mode),
    };

    /// <summary>
    /// Length of one transmission in milliseconds: FT8 is 79 symbols of 160 ms, FT4 is 105 symbols of 48 ms, FT2 is 105
    /// symbols of 24 ms, WSPR is 162 symbols of 8192/12000 s.
    /// </summary>
    public static int TxMilliseconds(Mode mode) => mode switch
    {
        Mode.Ft8 => 12_640,
        Mode.Ft4 => 5_040,
        Mode.Ft2 => Ft2Timing.TxMilliseconds,
        Mode.Wspr => WsprTiming.TxMilliseconds,
        _ => throw NoSlots(mode),
    };

    /// <summary>When a transmission ends, measured from the start of its slot.</summary>
    public static TimeSpan TxEnd(Mode mode) => TimeSpan.FromMilliseconds(TxStartMilliseconds(mode) + TxMilliseconds(mode));

    /// <summary>
    /// Signal bandwidth in hertz, used for transmit offset occupancy and the band-edge guard. RTTY is the 170 Hz shift plus its
    /// keying sidebands. WSPR is its whole 1400 to 1600 Hz window rather than its 6 Hz signal, so the guard checks the window
    /// (docs/10-wspr.md section 3, owner 2026-11-26).
    /// </summary>
    public static int OccupiedBandwidthHz(Mode mode) => mode switch
    {
        Mode.Ft8 => 50,
        Mode.Ft4 => 90,
        Mode.Ft2 => Ft2Timing.OccupiedBandwidthHz,
        Mode.Psk31 => 60,
        Mode.Psk63 => 120,
        Mode.Rtty => 250,
        Mode.Wspr => WsprTiming.WindowHighHz - WsprTiming.WindowLowHz,
        _ => throw Unknown(mode),
    };

    /// <summary>
    /// The width of an RTTY signal with <paramref name="shiftHz"/> between mark and space at <paramref name="baud"/>:
    /// the shift plus a keying sideband of about the baud rate either side (170 Hz at 45.45 baud is about 260 Hz).
    /// </summary>
    public static int RttyBandwidthHz(int shiftHz, double baud) => shiftHz + (int)Math.Ceiling(2 * baud);

    /// <summary>The ADIF mode and submode for a contact made in this mode (ADIF 3.1.6; FT2 was added in ADIF 3.1.7).</summary>
    public static (string Mode, string? Submode) Adif(Mode mode) => mode switch
    {
        Mode.Ft8 => ("FT8", null),
        Mode.Ft4 => ("MFSK", "FT4"),
        Mode.Ft2 => ("MFSK", "FT2"),
        Mode.Psk31 => ("PSK", "PSK31"),
        Mode.Psk63 => ("PSK", "PSK63"),
        Mode.Rtty => ("RTTY", null),
        Mode.Wspr => ("WSPR", null),
        _ => throw Unknown(mode),
    };

    /// <summary>Upper-case display name.</summary>
    public static string Name(Mode mode) => mode switch
    {
        Mode.Ft8 => "FT8",
        Mode.Ft4 => "FT4",
        Mode.Ft2 => "FT2",
        Mode.Psk31 => "PSK31",
        Mode.Psk63 => "PSK63",
        Mode.Rtty => "RTTY",
        Mode.Wspr => "WSPR",
        _ => throw Unknown(mode),
    };

    /// <summary>Parses the name of an <see cref="Operable"/> mode ("FT8", "FT2", ...), case-insensitive.</summary>
    public static bool TryParse(string? text, out Mode mode)
    {
        foreach (var m in Operable)
        {
            if (string.Equals(text, Name(m), StringComparison.OrdinalIgnoreCase)) { mode = m; return true; }
        }
        mode = Mode.Ft8;
        return false;
    }

    /// <summary>Returns FT8, FT4 or FT2 unchanged and throws for any other mode (the <c>jt9</c> and FT encoder helpers).</summary>
    public static Mode Slotted(Mode mode) =>
        IsSlotted(mode) ? mode : throw new ArgumentOutOfRangeException(nameof(mode), mode, $"{mode} is not FT8, FT4 or FT2.");

    private static ArgumentOutOfRangeException NoSlots(Mode mode) => new(nameof(mode), mode, $"{mode} has no time slots.");

    private static ArgumentOutOfRangeException Unknown(Mode mode) => new(nameof(mode), mode, "Unknown mode.");
}
