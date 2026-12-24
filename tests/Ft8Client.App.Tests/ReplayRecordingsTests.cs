// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using FluentAssertions;
using Ft8Client.App.Engine;
using Ft8Client.Core;

namespace Ft8Client.App.Tests;

public class ReplayRecordingsTests
{
    [Fact]
    public void Problem_SamplesFolder_IsNull() =>
        ReplayRecordings.Problem(Path.Combine(TestPaths.Samples, "ft8")).Should().BeNull();

    [Fact]
    public void Problem_SingleWavFile_IsNull()
    {
        var wav = Directory.EnumerateFiles(Path.Combine(TestPaths.Samples, "ft8"), "*.wav").First();
        ReplayRecordings.Problem(wav).Should().BeNull();
    }

    [Fact]
    public void Problem_WavOnlyInSubfolder_IsNull()
    {
        var dir = Directory.CreateTempSubdirectory("costas-replay-sub");
        try
        {
            var sub = Directory.CreateDirectory(Path.Combine(dir.FullName, "ft8"));
            File.WriteAllBytes(Path.Combine(sub.FullName, "slot.wav"), [0]);
            ReplayRecordings.Problem(dir.FullName).Should().BeNull();
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void Problem_MissingFolder_SaysNotFoundWithFullPath()
    {
        var missing = Path.Combine(Path.GetTempPath(), "costas-no-such-" + Guid.NewGuid());

        var problem = ReplayRecordings.Problem(missing);

        problem.Should().Contain("was not found").And.Contain(Path.GetFullPath(missing)).And.Contain("neither the radio nor the sound card");
    }

    [Fact]
    public void Problem_RelativeMissingFolder_ShowsWhereItLooked()
    {
        var name = "costas-no-such-" + Guid.NewGuid();

        ReplayRecordings.Problem(name).Should().Contain(Path.GetFullPath(name));
    }

    [Fact]
    public void Problem_FolderWithNoWav_SaysSo()
    {
        var dir = Directory.CreateTempSubdirectory("costas-replay-empty");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "notes.txt"), "not audio");
            ReplayRecordings.Problem(dir.FullName).Should().Contain("holds no WAV files");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void Silent_AnySlot_IsSilence()
    {
        var source = SimulatedSlotSource.Silent();
        var slot = new DateTime(2026, 12, 24, 15, 0, 0, DateTimeKind.Utc);

        source.Files.Should().BeEmpty();
        source.BeginSlot(slot, Mode.Ft8);
        var audio = source.Cutoff(slot, Mode.Ft8)!;
        audio.Samples12k.Should().HaveCount(ModeInfo.RecordSamples(Mode.Ft8)).And.OnlyContain(s => s == 0);
        source.BeginSlot(slot, Mode.Wspr);
        source.Cutoff(slot, Mode.Wspr)!.Samples12k.Should().OnlyContain(s => s == 0);
    }
}
