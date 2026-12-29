// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

public class LogRestoreAtStartTests
{
    private static void MakeLog(string path, int contacts)
    {
        var db = new SqliteDatabase(path);
        new QsoRepository(db).UpsertMany(Enumerable.Range(0, contacts).Select(i => new QsoRecord
        {
            ProfileId = "home", Call = "K" + i, Band = "20m", Mode = "FT8", StationCallsign = "N0CALL",
            QsoDateOn = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(i * 3),
        }));
        db.Checkpoint();
    }

    [Fact]
    public async Task StartAsync_CopyStaged_OpensWithTheCopyAndKeepsTheOldLog()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-restore-start-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
        settings.Profile.Callsign = "N0CALL";
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        MakeLog(Path.Combine(dir, "costas.db"), 5);
        var copy = Path.Combine(dir, "copy.db");
        MakeLog(copy, 2);
        new LogRestore(Path.Combine(dir, "costas.db")).Stage(copy, new DateTime(2026, 12, 22, 9, 30, 0, DateTimeKind.Utc)).Ok.Should().BeTrue();
        SqliteDatabase.ReleasePool(Path.Combine(dir, "costas.db"));
        SqliteDatabase.ReleasePool(copy);

        SqliteDatabase? database = null;
        try
        {
            await using (var host = await AppHost.StartAsync(TestHost.Args(dir)))
            {
                database = host.Database;
                host.RestoredAtStart.Should().Be(new LogRestoreOutcome(true, LogRestoreProblem.None, 2, Path.Combine(dir, "costas-before-restore-20261222-093000.db")));
                host.Qsos.Count().Should().Be(2);
            }
            var kept = new SqliteDatabase(Path.Combine(dir, "costas-before-restore-20261222-093000.db"));
            new QsoRepository(kept).Count().Should().Be(5);
            kept.Checkpoint();
            File.Exists(Path.Combine(dir, "restore-pending.db")).Should().BeFalse();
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

    [Fact]
    public async Task DisposeAsync_AfterARun_LeavesNoJournalBesideTheLog()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-exit-journal-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
        settings.Profile.Callsign = "N0CALL";
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        try
        {
            await using (var host = await AppHost.StartAsync(TestHost.Args(dir)))
            {
                host.RestoredAtStart.Should().BeNull();
                host.Qsos.Insert(new QsoRecord
                {
                    ProfileId = "home", Call = "K1ABC", Band = "20m", Mode = "FT8", StationCallsign = "N0CALL", Source = QsoSource.Local,
                    QsoDateOn = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
                });
            }
            var wal = new FileInfo(Path.Combine(dir, "costas.db-wal"));
            (!wal.Exists || wal.Length == 0).Should().BeTrue("costas.db must hold the whole log once Costas has closed");
        }
        finally
        {
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }
}
