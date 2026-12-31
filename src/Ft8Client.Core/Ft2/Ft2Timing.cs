// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Ft2;

/// <summary>
/// FT2 timing and tone constants (docs/12-ft2.md). FT2 is FT4's frame (105 symbols with ramps, four 4×4 Costas arrays,
/// LDPC(174,91), the same scrambling and Gray code) sent at twice FT4's symbol rate: 288 samples per symbol at 12 kHz,
/// 3.75 s slots. Checked against the WS 3.2.0 source (its FT2 transmitter calls WSJT-X's FT4 encoder with 288 samples
/// per symbol) and against another open-source FT2 program's source (the same tones and GFSK waveform), finding V-FT2-1.
/// </summary>
public static class Ft2Timing
{
    /// <summary>Sample rate of the symbol timing and of the decoder's audio.</summary>
    public const int SampleRate = 12_000;

    /// <summary>Slot length in milliseconds: 3.75 s, 16 slots a minute, so slot parity carries on across minutes.</summary>
    public const int SlotMilliseconds = 3_750;

    /// <summary>Channel symbols in one transmission, the two ramp symbols included (FT4's 103 + 2).</summary>
    public const int SymbolCount = 105;

    /// <summary>Samples per symbol at 12 kHz (FT4 has 576).</summary>
    public const int SymbolSamples12k = 288;

    /// <summary>Symbol period in seconds: 24 ms.</summary>
    public const double SymbolSeconds = (double)SymbolSamples12k / SampleRate;

    /// <summary>Spacing between the four tones in hertz, 12000 / 288, about 41.667 Hz (modulation index 1).</summary>
    public const double ToneSpacingHz = (double)SampleRate / SymbolSamples12k;

    /// <summary>Length of one transmission in milliseconds: 105 symbols of 24 ms, 2.52 s.</summary>
    public const int TxMilliseconds = SymbolCount * SymbolSamples12k * 1000 / SampleRate;

    /// <summary>
    /// Delay from slot start to the start of transmit audio in milliseconds. Other FT2 programs start between 0.15 s
    /// (WS) and about 0.45 s; 0.3 s lands a signal near the middle of every decoder's search
    /// window (finding V-FT2-3) and leaves 0.93 s after the transmission for the radio to switch back.
    /// </summary>
    public const int TxStartMilliseconds = 300;

    /// <summary>
    /// The stretch factor: <c>jt9</c>'s FT4 decoder reads FT2 audio repeated sample by sample, which is an FT4 signal at
    /// half the frequency. The WS FT2 decoder does the same (finding V-FT2-2).
    /// </summary>
    public const int Stretch = 2;

    /// <summary>
    /// Samples of FT2 audio the decoder reads per slot: half of FT4's 72,576, so 3.024 s, which is what <c>jt9</c>'s FT4
    /// decoder reads once stretched.
    /// </summary>
    public const int DecodeSamples = 72_576 / Stretch;

    /// <summary>
    /// Samples skipped at the start of the slot before the decoder's audio begins (100 ms). The FT4 search covers
    /// signals starting from 0 to 0.76 s into its audio; skipping 0.1 s moves that to 0.1 to 0.86 s of the slot, where
    /// FT2 signals arrive (finding V-FT2-3).
    /// </summary>
    public const int DecodeLeadSamples = 1_200;

    /// <summary>Samples recorded per slot: the lead plus the decoder's audio, 3.124 s.</summary>
    public const int RecordSamples = DecodeLeadSamples + DecodeSamples;

    /// <summary>
    /// When the slot's audio is cut and handed to the decoder, in milliseconds from slot start: the recorded 3.124 s
    /// plus 50 ms for the capture to catch up, as FT4's 6.1 s cut-off follows its 6.048 s.
    /// </summary>
    public const int CaptureCutoffMilliseconds = RecordSamples * 1000 / SampleRate + 50;

    /// <summary>
    /// Latest audio start after the Tx start for a whole message: it then starts by 0.7 s and ends by 3.22 s, inside
    /// the slot, and decoders still find it (simulated: a whole message starting up to 0.8 s into the slot decodes,
    /// 0.9 s never; finding V-FT2-3). FT8 and FT4 use the operator's setting (1 s by default); FT2 is never later.
    /// </summary>
    public static readonly TimeSpan LateStartCap = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Latest moment after the Tx start at which a transmission still starts in the current slot: a Call or CQ click,
    /// or an automatic reply whose decode came late. Past <see cref="LateStartCap"/> the message keeps its place in the
    /// slot and the part already past is left out; with the usual 0.2 s PTT lead that is at most 0.75 s of it.
    /// Measured with Costas's encoder and <c>jt9</c> (finding V-FT2-4 in docs/12-ft2.md): a message 0.75 s short still
    /// decodes about as well as a whole one, because it keeps the second sync block (symbols 34 to 37, from 0.82 s);
    /// 1 s short loses it and mostly fails.
    /// </summary>
    public static readonly TimeSpan CommandStartCap = TimeSpan.FromMilliseconds(550);

    /// <summary>The most of an FT2 message that may be left out by a late start (V-FT2-4).</summary>
    public static readonly TimeSpan MaxMissing = TimeSpan.FromMilliseconds(750);

    /// <summary>
    /// Clock offset above which FT2 refuses to transmit, whatever the general clock limit says: a signal more than
    /// half a second early or late falls outside other stations' decoders.
    /// </summary>
    public const double ClockBlockSeconds = 0.5;

    /// <summary>Signal bandwidth in hertz: four tones 41.667 Hz apart plus the keying sidebands.</summary>
    public const int OccupiedBandwidthHz = 175;

    /// <summary>
    /// Highest audio frequency of a whole-band FT2 decode. FT2 stations spread wider than FT8 and FT4 (the WS sample
    /// recordings have signals past 3 kHz), so FT2 is decoded up to 4 kHz where the radio passes it; FT8 and FT4 stop
    /// at 3 kHz.
    /// </summary>
    public const int DecodeHighHz = 4_000;

    /// <summary>Slot length.</summary>
    public static TimeSpan SlotLength { get; } = TimeSpan.FromMilliseconds(SlotMilliseconds);

    /// <summary>When the slot's audio is handed to the decoder, measured from slot start.</summary>
    public static TimeSpan CaptureCutoff { get; } = TimeSpan.FromMilliseconds(CaptureCutoffMilliseconds);
}
