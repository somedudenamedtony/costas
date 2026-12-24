// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using FluentAssertions;
using Ft8Client.App.Engine;
using Ft8Client.Audio.Backends;
using Ft8Client.Core.Services;
using Ft8Client.Data.Database;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

/// <summary>
/// Issue #311: <c>--simulate</c> with recordings that are not there used to open the live sound card (the radio's audio)
/// while the radio itself was simulated, and an empty folder stopped Costas at start-up. Now the app starts, opens no
/// sound card and no radio, and the audio light says why.
/// </summary>
public class ReplayMissingRecordingsTests
{
    [Fact]
    public Task StartAsync_ReplayFolderMissing_OpensNoSoundCardAndSaysWhy() =>
        WithReplay(home => Path.Combine(home, "no-such-recordings"), "was not found");

    [Fact]
    public Task StartAsync_ReplayFolderWithNoWav_StartsAndSaysWhy() =>
        WithReplay(home =>
        {
            var empty = Directory.CreateDirectory(Path.Combine(home, "empty-recordings")).FullName;
            File.WriteAllText(Path.Combine(empty, "readme.txt"), "no audio here");
            return empty;
        }, "holds no WAV files");

    [Fact]
    public Task StartAsync_ReplayFolderWithRecordings_ReplaysThem() =>
        WithReplay(_ => Path.Combine(TestPaths.Samples, "ft8"), null);

    private static async Task WithReplay(Func<string, string> folder, string? problem)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-replay-missing-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
        settings.Profile.Callsign = "N0CALL";
        settings.Profile.Grid = "DN40";
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir, simulate: folder(dir)));
            database = host.Database;

            host.Simulating.Should().BeTrue();
            host.Plan.SimulatedRig.Should().BeTrue("replaying never opens the real radio");
            host.AudioBackend.Should().BeOfType<NullAudioBackend>("replaying never opens the sound card");
            var audio = host.Session.Snapshot.Services[ServiceNames.Audio];
            if (problem is null)
            {
                audio.Health.Should().Be(ServiceHealth.Ok);
            }
            else
            {
                audio.Health.Should().Be(ServiceHealth.Down);
                audio.Message.Should().Contain(problem).And.Contain("neither the radio nor the sound card");
            }
        }
        finally
        {
            if (database is not null)
            {
                using var connection = database.Open();
                SqliteConnection.ClearPool(connection);
            }
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }
}
