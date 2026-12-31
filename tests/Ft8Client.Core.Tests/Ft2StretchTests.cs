// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Decoding;
using Ft8Client.Core.Ft2;

namespace Ft8Client.Core.Tests;

public class Ft2StretchTests
{
    private static readonly DateTime Slot = new(2026, 12, 30, 12, 0, 3, 750, DateTimeKind.Utc);

    [Fact]
    public void Stretch_FullRecording_SkipsLeadAndRepeatsEachSample()
    {
        var input = new short[Ft2Timing.RecordSamples];
        for (var i = 0; i < input.Length; i++) input[i] = (short)(i % 30_000);

        var output = Ft2Stretch.Stretch(input);

        output.Should().HaveCount(Ft2Stretch.Ft4Samples);
        for (var i = 0; i < Ft2Timing.DecodeSamples; i++)
        {
            var expected = input[Ft2Timing.DecodeLeadSamples + i];
            if (output[2 * i] != expected || output[2 * i + 1] != expected)
                Assert.Fail($"sample {i}: {output[2 * i]},{output[2 * i + 1]} instead of {expected} twice");
        }
    }

    [Fact]
    public void Stretch_ShortRecording_PadsWithSilence()
    {
        var input = Enumerable.Repeat((short)1_000, Ft2Timing.DecodeLeadSamples + 10).ToArray();

        var output = Ft2Stretch.Stretch(input);

        output.Should().HaveCount(Ft2Stretch.Ft4Samples);
        output.Take(20).Should().OnlyContain(v => v == 1_000);
        output.Skip(20).Should().OnlyContain(v => v == 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(Ft2Timing.DecodeLeadSamples)]
    public void Stretch_NothingPastTheLead_AllSilence(int length)
    {
        var output = Ft2Stretch.Stretch(Enumerable.Repeat((short)500, length).ToArray());

        output.Should().HaveCount(Ft2Stretch.Ft4Samples).And.OnlyContain(v => v == 0);
    }

    [Fact]
    public void Stretch_LongerRecording_KeepsOneDecodeAndDropsTheTail()
    {
        var input = new short[Ft2Timing.RecordSamples + 5_000];
        Array.Fill(input, (short)7);
        input[Ft2Timing.RecordSamples] = 9_999; // first sample past one decode's worth

        var output = Ft2Stretch.Stretch(input);

        output.Should().HaveCount(Ft2Stretch.Ft4Samples).And.OnlyContain(v => v == 7);
    }

    [Fact]
    public void ToFt4Slot_Ft2Slot_SameStartModeFt4StretchedAudio()
    {
        var samples = new short[Ft2Timing.RecordSamples];
        samples[Ft2Timing.DecodeLeadSamples] = 123;

        var ft4 = Ft2Stretch.ToFt4(new SlotAudio(Slot, Mode.Ft2, samples));

        ft4.SlotStartUtc.Should().Be(Slot);
        ft4.Mode.Should().Be(Mode.Ft4);
        ft4.Samples12k.Should().HaveCount(ModeInfo.DecoderSamples(Mode.Ft4));
        ft4.Samples12k[0].Should().Be(123);
        ft4.Samples12k[1].Should().Be(123);
    }

    [Theory]
    [InlineData(Mode.Ft8)]
    [InlineData(Mode.Ft4)]
    public void ToFt4Slot_NotFt2_Throws(Mode mode) =>
        FluentActions.Invoking(() => Ft2Stretch.ToFt4(new SlotAudio(Slot, mode, new short[10]))).Should().Throw<ArgumentException>();

    [Fact]
    public void ToFt4Slot_Null_Throws() =>
        FluentActions.Invoking(() => Ft2Stretch.ToFt4((SlotAudio)null!)).Should().Throw<ArgumentNullException>();

    [Fact]
    public void ToFt4Context_DefaultRange_HalvesEveryFrequency()
    {
        var ctx = new DecodeContext("W7LIT", "DN40", "K1ABC", "FN42", LowHz: 200, HighHz: 4000, Depth: 3, QsoProgress: 2, RxOffsetHz: 1500)
        {
            Quick = true,
        };

        var ft4 = Ft2Stretch.ToFt4(ctx);

        ft4.LowHz.Should().Be(100);
        ft4.HighHz.Should().Be(2000);
        ft4.RxOffsetHz.Should().Be(750);
        ft4.Should().BeEquivalentTo(ctx, o => o.Excluding(c => c.LowHz).Excluding(c => c.HighHz).Excluding(c => c.RxOffsetHz));
    }

    [Fact]
    public void ToFt4Context_OddFrequencies_RangeOnlyGrows()
    {
        var ft4 = Ft2Stretch.ToFt4(DecodeContext.Anonymous with { LowHz = 201, HighHz = 3001, RxOffsetHz = 1501 });

        ft4.LowHz.Should().Be(100, "rounded down, so nothing at the low edge is lost");
        ft4.HighHz.Should().Be(1501, "rounded up, so nothing at the high edge is lost");
        ft4.RxOffsetHz.Should().Be(750);
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(1000, 500)]
    [InlineData(0, 0)]
    public void ToFt4Context_EmptyOrInvertedRange_StillAtLeastOneHertzWide(int low, int high)
    {
        var ft4 = Ft2Stretch.ToFt4(DecodeContext.Anonymous with { LowHz = low, HighHz = high });

        ft4.HighHz.Should().BeGreaterThan(ft4.LowHz);
        ft4.LowHz.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void ToFt4Context_Negative_ClampedToZero()
    {
        var ft4 = Ft2Stretch.ToFt4(DecodeContext.Anonymous with { LowHz = -50, RxOffsetHz = -10 });

        ft4.LowHz.Should().Be(0);
        ft4.RxOffsetHz.Should().Be(0);
    }

    [Theory]
    [InlineData(-0.1, -0.2)]
    [InlineData(0.0, -0.15)]
    [InlineData(0.4, 0.05)]
    [InlineData(-0.5, -0.4)]
    [InlineData(1.0, 0.35)]
    [InlineData(0.3, 0.0)]
    public void Dt_Ft4DecoderDt_Ft2SlotDt(double ft4Dt, double ft2Dt) => Ft2Stretch.Dt(ft4Dt).Should().BeApproximately(ft2Dt, 1e-9);

    [Fact]
    public void Dt_SignalAtHalfSecond_IsZero()
    {
        // A signal 0.5 s into the FT2 slot is 0.4 s after the lead, 0.8 s into the stretched audio: FT4 DT 0.3.
        var ft4Dt = (0.5 - Ft2Timing.DecodeLeadSamples / (double)Ft2Timing.SampleRate) * Ft2Timing.Stretch - 0.5;

        Ft2Stretch.Dt(ft4Dt).Should().Be(0);
    }

    [Fact]
    public void FromFt4_Decode_DoublesFrequencyMapsDtKeepsTheRest()
    {
        var d = new Decode(Slot, -7, -0.1, 750, "CQ K1ABC FN42", LowConfidence: true, APriori: 2);

        var ft2 = Ft2Stretch.FromFt4(d);

        ft2.OffsetHz.Should().Be(1500);
        ft2.Dt.Should().Be(-0.2);
        ft2.Snr.Should().Be(-7, "the FT4 decoder's SNR is kept, as WS does");
        ft2.Should().BeEquivalentTo(d, o => o.Excluding(x => x.OffsetHz).Excluding(x => x.Dt));
    }

    [Fact]
    public void FromFt4_Null_Throws() =>
        FluentActions.Invoking(() => Ft2Stretch.FromFt4(null!)).Should().Throw<ArgumentNullException>();
}
