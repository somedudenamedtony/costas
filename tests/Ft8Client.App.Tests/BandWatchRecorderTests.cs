// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;
using Ft8Client.Core.History;
using Ft8Client.Core.Time;
using Ft8Client.Data.Database;
using Ft8Client.Data.Journal;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;

namespace Ft8Client.App.Tests;

public sealed class BandWatchRecorderTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 10, 12, 18, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ft8bw-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static DateTime At(int day, int hour) => new(2026, 10, day, hour, 15, 0, DateTimeKind.Utc);

    [Fact]
    public void OnSlotDecoded_RealReceive_CountsTheSlot()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);
        var recorder = new BandWatchRecorder(repo, realReceive: true, a => a());

        recorder.OnSlotDecoded(At(1, 13), "20m", "FT8");
        recorder.OnSlotDecoded(At(1, 13).AddSeconds(15), "20m", "FT8");

        repo.All().Should().ContainSingle().Which.Slots.Should().Be(2);
    }

    [Fact]
    public void OnSlotDecoded_SimulationOrReplay_RecordsNothing()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);
        var posted = 0;
        var recorder = new BandWatchRecorder(repo, realReceive: false, a => { posted++; a(); });

        recorder.OnSlotDecoded(At(1, 13), "20m", "FT8");

        posted.Should().Be(0);
        repo.All().Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void OnSlotDecoded_NoBand_RecordsNothing(string band)
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);

        new BandWatchRecorder(repo, realReceive: true, a => a()).OnSlotDecoded(At(1, 13), band, "FT8");

        repo.All().Should().BeEmpty();
    }

    [Fact]
    public void OnSlotDecoded_SavesThroughThePostedQueue()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);
        var queued = new List<Action>();
        var recorder = new BandWatchRecorder(repo, realReceive: true, queued.Add);

        recorder.OnSlotDecoded(At(1, 13), "20m", "FT8");

        repo.All().Should().BeEmpty();
        queued.Should().ContainSingle();
        queued[0]();
        repo.All().Should().ContainSingle();
    }

    [Fact]
    public void Prune_OldHours_Deleted()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new BandWatchRepository(db);
        repo.AddSlot(Now - BandWatchRepository.Retention - TimeSpan.FromDays(2), "20m", "FT8");
        repo.AddSlot(Now.AddHours(-1), "20m", "FT8");

        new BandWatchRecorder(repo, realReceive: false, a => a()).Prune(Now);

        repo.All().Should().ContainSingle().Which.Day.Should().Be(new DateOnly(2026, 10, 12));
    }

    [Fact]
    public async Task Describe_WithListenedHours_AddsTheDaysYouListened()
    {
        var j = new DecodeJournal(_dir);
        foreach (var utc in new[] { At(1, 13), At(2, 14) }) j.Append(utc, [DecodeJournal.Format(utc, 14_074_000, false, "FT8", -10, 0.1, 1200, "CQ JT1AA ON47")]);
        var listened = new List<ListenedHour>();
        for (var d = 1; d <= 4; d++) listened.Add(new ListenedHour(new DateOnly(2026, 10, d), 13, "20m", "FT8", 200));
        var history = new HeardHistoryService(_dir, ReferenceData.LoadCountries(), new ManualClock(Now), () => listened);

        await history.Refresh();

        history.Describe("JT").Should().Be(
            "Heard 2 times, always on 20 m between 13:00 and 15:00 UTC, last heard 2 Oct. Heard on 20 m on 2 of the 4 days you listened there between 13:00 and 15:00 UTC.");
    }

    [Fact]
    public async Task Describe_ListenedHoursUnreadable_SentenceWithoutThem()
    {
        var j = new DecodeJournal(_dir);
        foreach (var utc in new[] { At(1, 13), At(2, 14) }) j.Append(utc, [DecodeJournal.Format(utc, 14_074_000, false, "FT8", -10, 0.1, 1200, "CQ JT1AA ON47")]);
        var history = new HeardHistoryService(_dir, ReferenceData.LoadCountries(), new ManualClock(Now),
            () => throw new InvalidOperationException("database closed"));

        await history.Refresh();

        history.Error.Should().BeNull();
        history.Listening.Should().BeNull();
        history.Describe("JT").Should().Be("Heard 2 times, always on 20 m between 13:00 and 15:00 UTC, last heard 2 Oct.");
    }
}
