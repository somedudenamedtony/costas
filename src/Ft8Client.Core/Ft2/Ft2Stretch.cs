// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Decoding;

namespace Ft8Client.Core.Ft2;

/// <summary>
/// Turns an FT2 slot into something <c>jt9</c>'s FT4 decoder reads, and its decodes back (docs/12-ft2.md, finding
/// V-FT2-2). Each FT2 sample is repeated once, which makes FT2's 24 ms symbols and 41.667 Hz tones into FT4's 48 ms and
/// 20.833 Hz at half the audio frequency. The decode then halves the frequency range in, doubles each decode's
/// frequency out, and maps its time offset back to the FT2 slot, so DT 0 is a signal starting 0.5 s into the slot, as
/// in WS. SNR is left as the FT4 decoder reports it, as WS does.
/// </summary>
public static class Ft2Stretch
{
    /// <summary>Number of samples handed to <c>jt9</c>: one FT4 decode's worth (72,576).</summary>
    public const int Ft4Samples = Ft2Timing.DecodeSamples * Ft2Timing.Stretch;

    // FT4's DT 0 is a signal 0.5 s into its audio, which is 0.25 s of FT2 audio after the lead.
    private const double Ft4DtZeroSeconds = 0.5;
    private const double LeadSeconds = (double)Ft2Timing.DecodeLeadSamples / Ft2Timing.SampleRate;

    /// <summary>
    /// The FT4-decoder audio for an FT2 slot recorded from its start: the lead skipped, the next
    /// <see cref="Ft2Timing.DecodeSamples"/> samples each written twice, silence where the recording is shorter.
    /// </summary>
    public static short[] Stretch(ReadOnlySpan<short> slotSamples)
    {
        var output = new short[Ft4Samples];
        var available = Math.Clamp(slotSamples.Length - Ft2Timing.DecodeLeadSamples, 0, Ft2Timing.DecodeSamples);
        for (var i = 0; i < available; i++)
        {
            var v = slotSamples[Ft2Timing.DecodeLeadSamples + i];
            output[2 * i] = v;
            output[2 * i + 1] = v;
        }
        return output;
    }

    /// <summary>The FT4 slot to decode for an FT2 slot: same start time, stretched audio, mode FT4.</summary>
    public static SlotAudio ToFt4(SlotAudio slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (slot.Mode != Mode.Ft2) throw new ArgumentException($"{slot.Mode} is not FT2.", nameof(slot));
        return new SlotAudio(slot.SlotStartUtc, Mode.Ft4, Stretch(slot.Samples12k));
    }

    /// <summary>The decoder settings for the stretched audio: every audio frequency halved.</summary>
    public static DecodeContext ToFt4(DecodeContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var low = Math.Max(0, ctx.LowHz / Ft2Timing.Stretch);
        var high = Math.Max(low + 1, (ctx.HighHz + Ft2Timing.Stretch - 1) / Ft2Timing.Stretch);
        return ctx with { LowHz = low, HighHz = high, RxOffsetHz = Math.Max(0, ctx.RxOffsetHz / Ft2Timing.Stretch) };
    }

    /// <summary>An FT4 decode of stretched audio as the FT2 decode it is: frequency doubled, time offset mapped back.</summary>
    public static Decode FromFt4(Decode d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return d with { OffsetHz = d.OffsetHz * Ft2Timing.Stretch, Dt = Dt(d.Dt) };
    }

    /// <summary>
    /// The FT2 time offset for an FT4 decoder's DT: the signal starts at <c>dt + 0.5</c> s of the stretched audio, half
    /// that after the lead in the FT2 slot, and FT2's DT 0 is 0.5 s into the slot. Rounded to 0.01 s.
    /// </summary>
    public static double Dt(double ft4Dt) =>
        Math.Round((ft4Dt + Ft4DtZeroSeconds) / Ft2Timing.Stretch + LeadSeconds - Ft4DtZeroSeconds, 2, MidpointRounding.AwayFromZero);
}
