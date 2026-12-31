// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Ft2;
using Ft8Client.Decoding;
using Ft8Client.Tests.Shared;

namespace Ft8Client.Decoding.Tests;

/// <summary>
/// The FT2 path of <see cref="Jt9Decoder"/> against a stand-in jt9 that keeps its arguments and its WAV and answers
/// with one FT4 decode: FT2 goes in as FT4 on stretched audio with halved frequencies, and comes out as FT2.
/// </summary>
public class Jt9DecoderFt2Tests
{
    private static readonly DateTime Slot = new(2026, 12, 30, 12, 0, 3, 750, DateTimeKind.Utc);

    private const string Ft4Line = "000000  -8 -0.1  750 +  CQ K1ABC FN42";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Writes args.txt and got.wav into dir, prints the lines.
    private static string StandIn(string dir, params string[] lines)
    {
        string exe;
        if (OperatingSystem.IsWindows())
        {
            exe = Path.Combine(dir, "jt9.cmd");
            var body = "@echo off\r\n" +
                       $"echo %*>\"{dir}\\args.txt\"\r\n" +
                       "for %%a in (%*) do set last=%%a\r\n" +
                       $"copy /y \"%last%\" \"{dir}\\got.wav\" >nul\r\n" +
                       string.Concat(lines.Select(l => "echo " + l.Replace("<", "^<").Replace(">", "^>") + "\r\n"));
            File.WriteAllText(exe, body);
        }
        else
        {
            exe = Path.Combine(dir, "jt9.sh");
            var body = "#!/bin/sh\n" +
                       $"echo \"$@\" > '{dir}/args.txt'\n" +
                       "for a in \"$@\"; do last=\"$a\"; done\n" +
                       $"cp \"$last\" '{dir}/got.wav'\n" +
                       string.Concat(lines.Select(l => "echo '" + l + "'\n"));
            ExecutableScript.Write(exe, body);
        }
        return exe;
    }

    private static short[] Ramp()
    {
        var samples = new short[Ft2Timing.RecordSamples];
        for (var i = 0; i < samples.Length; i++) samples[i] = (short)(i % 20_000);
        return samples;
    }

    [Fact]
    public async Task DecodeAsync_Ft2_RunsFt4OnStretchedAudioAndMapsTheDecodeBack()
    {
        var dir = Directory.CreateTempSubdirectory("ft8client-ft2").FullName;
        var decoder = new Jt9Decoder(new Jt9Options(StandIn(dir, Ft4Line, "<DecodeFinished>   0   1        0"), Path.Combine(dir, "tmp"), TimeSpan.FromSeconds(30)));
        var ctx = new DecodeContext("W7LIT", "DN40", null, null, LowHz: 200, HighHz: 4000, RxOffsetHz: 1500);
        var input = Ramp();

        var result = await decoder.DecodeAsync(new SlotAudio(Slot, Mode.Ft2, input), ctx, Ct);

        result.Status.Should().Be(DecodeStatus.Ok, result.Message);
        var d = result.Decodes.Should().ContainSingle().Which;
        d.Text.Should().Be("CQ K1ABC FN42");
        d.OffsetHz.Should().Be(1500);
        d.Dt.Should().Be(-0.2);
        d.Snr.Should().Be(-8);
        d.SlotStartUtc.Should().Be(Slot);

        var args = File.ReadAllText(Path.Combine(dir, "args.txt")).Trim();
        args.Should().StartWith("-5 -p 7 ");
        args.Should().Contain("-L 100 -H 2000 -f 750");
        args.Should().EndWith("261230_120003.wav");

        // Raw 16-bit samples after the 44-byte header that WavFile.Write puts first.
        var bytes = File.ReadAllBytes(Path.Combine(dir, "got.wav"));
        System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24, 4)).Should().Be(12_000);
        var wav = new short[(bytes.Length - 44) / 2];
        for (var i = 0; i < wav.Length; i++) wav[i] = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(44 + 2 * i, 2));
        wav.Should().Equal(Ft2Stretch.Stretch(input));
    }

    [Fact]
    public async Task DecodeAsync_Ft2NoDecodes_OkAndEmpty()
    {
        var dir = Directory.CreateTempSubdirectory("ft8client-ft2-none").FullName;
        var decoder = new Jt9Decoder(new Jt9Options(StandIn(dir, "<DecodeFinished>   0   0        0"), Path.Combine(dir, "tmp"), TimeSpan.FromSeconds(30)));

        var result = await decoder.DecodeAsync(new SlotAudio(Slot, Mode.Ft2, new short[50]), DecodeContext.Anonymous, Ct);

        result.Status.Should().Be(DecodeStatus.Ok, result.Message);
        result.Decodes.Should().BeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_Ft2ProcessHangsWithNoTimeoutSet_KilledAfterTheFt2Slot()
    {
        var dir = Directory.CreateTempSubdirectory("ft8client-ft2-hang").FullName;
        string exe;
        if (OperatingSystem.IsWindows())
        {
            exe = Path.Combine(dir, "hang.cmd");
            File.WriteAllText(exe, "@ping -n 60 127.0.0.1 > nul\r\n");
        }
        else
        {
            exe = Path.Combine(dir, "hang.sh");
            ExecutableScript.Write(exe, "#!/bin/sh\nsleep 60\n");
        }
        var decoder = new Jt9Decoder(new Jt9Options(exe, Path.Combine(dir, "tmp")));

        var result = await decoder.DecodeAsync(new SlotAudio(Slot, Mode.Ft2, new short[50]), DecodeContext.Anonymous, Ct);

        // FT2's limit is its 3.75 s slot, not FT4's 7.5 s; only the outcome is checked, not the time it took.
        result.Status.Should().Be(DecodeStatus.TimedOut);
        result.Message.Should().Contain("exceeded");
        result.Decodes.Should().BeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_Ft2MissingExecutable_ReportsFailed()
    {
        var dir = Directory.CreateTempSubdirectory("ft8client-ft2-missing").FullName;
        var decoder = new Jt9Decoder(new Jt9Options(Path.Combine(dir, "nope"), dir));

        var result = await decoder.DecodeAsync(new SlotAudio(Slot, Mode.Ft2, new short[50]), DecodeContext.Anonymous, Ct);

        result.Status.Should().Be(DecodeStatus.Failed);
        result.Decodes.Should().BeEmpty();
    }

    [Fact]
    public void BuildArguments_Ft2_RefusedAsItRunsAsFt4() =>
        FluentActions.Invoking(() => Jt9Decoder.BuildArguments(Mode.Ft2, DecodeContext.Anonymous, "/bin", "/w", "x.wav"))
            .Should().Throw<ArgumentException>();

    [Fact]
    public void Ft2Result_Decodes_EachMappedBack()
    {
        var r = new DecodeResult([new Decode(Slot, -3, 0.3, 600, "A", false), new Decode(Slot, 4, -0.5, 1000, "B", false)], TimeSpan.Zero, DecodeStatus.Ok);

        var ft2 = Jt9Decoder.Ft2Result(r);

        ft2.Decodes.Select(d => (d.OffsetHz, d.Dt)).Should().Equal((1200, 0.0), (2000, -0.4));
        ft2.Status.Should().Be(DecodeStatus.Ok);
    }
}
