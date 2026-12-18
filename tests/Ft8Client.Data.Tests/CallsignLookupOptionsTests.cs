// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Settings;

namespace Ft8Client.Data.Tests;

public sealed class CallsignLookupOptionsTests
{
    [Theory]
    [InlineData(null, false, true, "free")]
    [InlineData(null, true, true, "qrz")]
    [InlineData(null, true, false, "free")]
    [InlineData("free", true, true, "free")]
    [InlineData("QRZ", false, true, "qrz")]
    [InlineData(" off ", true, true, "off")]
    [InlineData("hamqth", false, true, "free")]
    public void Effective_SourceAndSavedLogin_PicksSource(string? source, bool qrzLogin, bool qrzEnabled, string expected) =>
        new CallsignLookupOptions { Source = source }.Effective(qrzLogin, qrzEnabled).Should().Be(expected);

    [Fact]
    public void SettingsStore_OlderFileWithoutLookup_LoadsUnchosenAndRoundTripsChoice()
    {
        var dir = Directory.CreateTempSubdirectory("costas-lookupopts-").FullName;
        try
        {
            var file = Path.Combine(dir, "settings.json");
            File.WriteAllText(file, """{"schema":5,"qrz":{"lookupEnabled":true}}""");
            var store = new SettingsStore(file);
            var loaded = store.Load();
            loaded.Lookup.Source.Should().BeNull("an older file has not chosen yet");

            loaded.Lookup.Source = CallsignLookupOptions.Off;
            store.Save(loaded);
            store.Load().Lookup.Source.Should().Be("off");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
