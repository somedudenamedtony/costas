// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Dapper;
using Ft8Client.Core.History;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;

namespace Ft8Client.Data.Tests;

public class BandWatchRepositoryTests
{
    private static DateTime Utc(int day, int hour, int minute, int second = 0) => new(2026, 12, day, hour, minute, second, DateTimeKind.Utc);

    [Fact]
    public void AddSlot_SlotsInOneHour_CountedInOneRow()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);

        repo.AddSlot(Utc(21, 13, 0), "20m", "FT8");
        repo.AddSlot(Utc(21, 13, 0, 15), "20m", "FT8");
        repo.AddSlot(Utc(21, 13, 59, 45), "20M", "FT8");

        repo.All().Should().ContainSingle().Which.Should().Be(new ListenedHour(new DateOnly(2026, 12, 21), 13, "20m", "FT8", 3));
    }

    [Fact]
    public void AddSlot_AcrossHourAndMidnight_NewRows()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);

        repo.AddSlot(Utc(21, 22, 59, 45), "40m", "FT8");
        repo.AddSlot(Utc(21, 23, 0), "40m", "FT8");
        repo.AddSlot(Utc(21, 23, 59, 45), "40m", "FT8");
        repo.AddSlot(Utc(22, 0, 0), "40m", "FT8");

        repo.All().OrderBy(h => h.Day).ThenBy(h => h.Hour).Should().Equal(
            new ListenedHour(new DateOnly(2026, 12, 21), 22, "40m", "FT8", 1),
            new ListenedHour(new DateOnly(2026, 12, 21), 23, "40m", "FT8", 2),
            new ListenedHour(new DateOnly(2026, 12, 22), 0, "40m", "FT8", 1));
    }

    [Fact]
    public void AddSlot_LocalTime_StoredAsUtc()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);
        var utc = Utc(21, 13, 0);

        repo.AddSlot(utc.ToLocalTime(), "20m", "FT8");

        repo.All().Single().Hour.Should().Be(13);
    }

    [Fact]
    public void AddSlot_OtherBandOrMode_SeparateRows()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);

        repo.AddSlot(Utc(21, 13, 0), "20m", "FT8");
        repo.AddSlot(Utc(21, 13, 0, 15), "20m", "FT4");
        repo.AddSlot(Utc(21, 13, 0, 30), "17m", "FT8");

        repo.All().Should().HaveCount(3).And.OnlyContain(h => h.Slots == 1);
    }

    [Fact]
    public void Prune_OlderThanTwoYears_Deleted()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);
        var now = Utc(22, 12, 0);
        repo.AddSlot(now - BandWatchRepository.Retention - TimeSpan.FromDays(1), "20m", "FT8");
        repo.AddSlot(now - BandWatchRepository.Retention + TimeSpan.FromDays(1), "20m", "FT8");
        repo.AddSlot(now, "20m", "FT8");

        repo.Prune(now).Should().Be(1);

        repo.All().Should().HaveCount(2).And.OnlyContain(h => h.Day > DateOnly.FromDateTime(now - BandWatchRepository.Retention));
        BandWatchRepository.Retention.Should().BeGreaterThanOrEqualTo(TimeSpan.FromDays(730));
    }

    [Fact]
    public void Open_DatabaseFromBeforeBandWatch_AddsTheTableAndKeepsData()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("ft8db").FullName, "old.db");
        // Make a version-9 database (as shipped before band_watch) holding one band statistic.
        _ = new SqliteDatabase(path);
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path + ";Pooling=False"))
        {
            c.Open();
            c.Execute("DROP TABLE band_watch; ALTER TABLE qso DROP COLUMN qrz_confirmed; PRAGMA user_version = 9;");
            c.Execute("INSERT INTO band_stat (slot_start_utc, band, mode, decodes) VALUES ('2026-12-21 13:00:00', '20m', 'FT8', 12)");
        }

        var db = new SqliteDatabase(path);
        new BandWatchRepository(db).AddSlot(Utc(21, 13, 0), "20m", "FT8");

        using var check = db.Open();
        SqliteDatabase.Version(check).Should().Be(SqliteDatabase.LatestVersion).And.BeGreaterThanOrEqualTo(10);
        check.ExecuteScalar<int>("SELECT decodes FROM band_stat").Should().Be(12);
        new BandWatchRepository(db).All().Should().ContainSingle();
    }
}
