// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Decoding;
using Ft8Client.Decoding;

namespace Ft8Client.Decoding.Tests;

/// <summary>Runs every sample through <see cref="Jt9Decoder"/> and compares with the golden output captured from jt9.</summary>
public class GoldenDecodeTests
{
    public static TheoryData<string> Samples()
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.EnumerateFiles(TestPaths.Samples, "*.wav", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (!SampleFile.IsJt9Slot(f)) continue;
            data.Add(Path.GetRelativePath(TestPaths.Samples, f));
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task DecodeAsync_SampleFile_MatchesGolden(string relative)
    {
        var jt9 = Jt9Locator.Find();
        Assert.SkipWhen(jt9 is null, "jt9 is not installed; run third_party/fetch or install WSJT-X.");

        var sample = SampleFile.Load(Path.Combine(TestPaths.Samples, relative), goldenSeries: Series(jt9!));
        sample.GoldenLines.Should().NotBeNull($"{relative} needs a .golden.txt (scripts/capture-golden.sh)");
        var expected = Jt9OutputParser.ParseAll(sample.GoldenLines!, sample.Audio.SlotStartUtc);

        var temp = Path.Combine(Path.GetTempPath(), "ft8client-tests", Guid.NewGuid().ToString("N"));
        var decoder = new Jt9Decoder(new Jt9Options(jt9!, temp, TimeSpan.FromSeconds(60)));
        var result = await decoder.DecodeAsync(sample.Audio, sample.GoldenContext!, TestContext.Current.CancellationToken);

        result.Status.Should().Be(DecodeStatus.Ok, result.Message);
        result.Decodes.Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
        expected.Should().NotBeEmpty();
    }

    /// <summary>
    /// The WSJT-X series of this jt9 ("3.0"), from <c>wsjtx_app_version</c> beside it or, where WSJT-X has none (its Mac
    /// installer), the VERSION file third_party/fetch-macos.sh writes; null when neither says.
    /// </summary>
    internal static string? Series(string jt9)
    {
        var version = Jt9Locator.Version(jt9);
        var file = Path.Combine(Path.GetDirectoryName(jt9) ?? ".", "..", "VERSION");
        if (version is null && File.Exists(file)) version = File.ReadAllText(file).Trim();
        var m = version is null ? null : System.Text.RegularExpressions.Regex.Match(version, @"(\d+)\.(\d+)");
        return m is { Success: true } ? $"{m.Groups[1].Value}.{m.Groups[2].Value}" : null;
    }

    [Fact]
    public void Load_SeriesWithItsOwnGolden_UsesIt_OtherwiseTheDefault()
    {
        var wav = Path.Combine(TestPaths.Samples, "ft8", "181201_180245.wav");

        var own = SampleFile.Load(wav, goldenSeries: "3.0");
        var other = SampleFile.Load(wav, goldenSeries: "9.9");
        var plain = SampleFile.Load(wav);

        own.GoldenLines.Should().Equal(Lines(wav, ".golden-3.0.txt"));
        other.GoldenLines.Should().Equal(Lines(wav, ".golden.txt"), "a series with no golden of its own uses the default");
        plain.GoldenLines.Should().Equal(Lines(wav, ".golden.txt"));
    }

    [Fact]
    public void Series_VersionFileBesideAMacJt9_GivesMajorAndMinor()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-series-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "bin"));
            File.WriteAllText(Path.Combine(dir, "VERSION"), "3.0.1\n");

            Series(Path.Combine(dir, "bin", "jt9")).Should().Be("3.0");
            File.Delete(Path.Combine(dir, "VERSION"));
            Series(Path.Combine(dir, "bin", "jt9")).Should().BeNull();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static List<string> Lines(string wav, string extension) =>
        [.. File.ReadAllLines(Path.ChangeExtension(wav, extension)).Where(l => !l.StartsWith('#'))];
}
