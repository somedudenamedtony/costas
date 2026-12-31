// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core;
using Ft8Client.Core.Bands;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Settings;

namespace Ft8Client.Data.Tests;

public class FrequencyTableFt2Tests
{
    [Fact]
    public void LoadFrequencies_Bundled_Ft2OnEveryFt8BandEachInsideItsLimits()
    {
        var t = ReferenceData.LoadFrequencies();

        t.Bands(Mode.Ft2).Should().BeEquivalentTo(t.Bands(Mode.Ft8));
        t.Find("20m", Mode.Ft2)!.DialHz.Should().Be(14_084_000);
        foreach (var e in t.Entries.Where(e => e.Mode == Mode.Ft2))
        {
            e.DialHz.Should().BeInRange(e.LowHz, e.HighHz, e.Band);
            BandPlan.BandOf(e.DialHz).Should().Be(e.Band);
            t.TransmitAllowed(e.Band, Mode.Ft2, e.DialHz, 1500, out var why).Should().BeTrue($"{e.Band}: {why}");
            t.Find(e.Band, Mode.Ft8)!.DialHz.Should().NotBe(e.DialHz, "FT2 has its own frequencies, away from FT8's");
        }
    }

    [Fact]
    public void TransmitAllowed_Ft2At60mChannelTop_175HzSignalMustFit()
    {
        var t = ReferenceData.LoadFrequencies();
        var e = t.Find("60m", Mode.Ft2)!;
        var room = (int)(e.HighHz - e.DialHz);

        t.TransmitAllowed("60m", Mode.Ft2, e.DialHz, room - 175, out _).Should().BeTrue();
        t.TransmitAllowed("60m", Mode.Ft2, e.DialHz, room - 174, out var why).Should().BeFalse("the top tone would be outside the limits");
        why.Should().Contain("outside");
    }

    [Fact]
    public void LoadFrequencies_EditedCopyFromBeforeFt2_GetsTheBundledFt2Rows()
    {
        var paths = new AppPaths(Directory.CreateTempSubdirectory("ft2freqs").FullName);
        File.WriteAllText(Path.Combine(paths.Root, "frequencies.json"),
            """[ { "band": "20m", "mode": "FT8", "dialHz": 14075000, "lowHz": 14000000, "highHz": 14350000 } ]""");

        var t = ReferenceData.LoadFrequencies(paths);

        t.Find("20m", Mode.Ft8)!.DialHz.Should().Be(14_075_000, "the operator's edit is kept");
        t.Find("20m", Mode.Ft2)!.DialHz.Should().Be(14_084_000);
        t.Bands(Mode.Ft2).Should().HaveCount(11);
    }

    [Fact]
    public void LoadFrequencies_EditedCopyWithItsOwnFt2Row_KeepsIt()
    {
        var paths = new AppPaths(Directory.CreateTempSubdirectory("ft2freqs-own").FullName);
        File.WriteAllText(Path.Combine(paths.Root, "frequencies.json"),
            """[ { "band": "20m", "mode": "FT2", "dialHz": 14090000, "lowHz": 14000000, "highHz": 14350000 } ]""");

        var t = ReferenceData.LoadFrequencies(paths);

        t.Find("20m", Mode.Ft2)!.DialHz.Should().Be(14_090_000);
        t.Bands(Mode.Ft2).Should().Equal("20m");
    }
}
