// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Dapper;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Microsoft.Data.Sqlite;

namespace Ft8Client.Data.Tests;

public sealed class LogRestoreTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 30, 0, DateTimeKind.Utc);
    private readonly string _dir = Directory.CreateTempSubdirectory("ft8restore").FullName;

    private string LogPath => Path.Combine(_dir, "costas.db");
    private string Aside => Path.Combine(_dir, "costas-before-restore-20261222-093000.db");

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_dir, "*.db", SearchOption.AllDirectories)) SqliteDatabase.ReleasePool(file);
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static QsoRecord Contact(int i) => new()
    {
        ProfileId = "home", Call = "K" + i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture), Band = "20m", Mode = "FT8",
        QsoDateOn = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(i * 3), StationCallsign = "W7LIT",
    };

    // A log of <paramref name="contacts"/> contacts at <paramref name="path"/>, closed (no journal left).
    private static void MakeLog(string path, int contacts)
    {
        var db = new SqliteDatabase(path);
        new QsoRepository(db).UpsertMany(Enumerable.Range(0, contacts).Select(Contact));
        db.Checkpoint();
    }

    private string Backup(int contacts)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "backups")).FullName;
        var path = Path.Combine(folder, "costas-2026-12-20.db");
        MakeLog(path, contacts);
        return path;
    }

    // The log as a crash leaves it: recent contacts only in costas.db-wal, no connection open.
    private void MakeCrashedLog(int contacts)
    {
        var live = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, "live")).FullName, "costas.db");
        var db = new SqliteDatabase(live);
        using (var hold = db.Open())
        {
            hold.Execute("PRAGMA wal_autocheckpoint=0;");
            new QsoRepository(db).UpsertMany(Enumerable.Range(0, contacts).Select(Contact));
            File.Copy(live, LogPath);
            File.Copy(live + "-wal", LogPath + "-wal");
        }
        db.Checkpoint();
    }

    private static int Count(string path)
    {
        var db = new SqliteDatabase(path);
        var n = new QsoRepository(db).Count();
        db.Checkpoint();
        return n;
    }

    [Fact]
    public void Stage_GoodCopy_StagedWithItsContactsAndTheBackupUntouched()
    {
        var backup = Backup(12);
        var before = File.ReadAllBytes(backup);
        var restore = new LogRestore(LogPath);

        var check = restore.Stage(backup, Now);

        check.Should().Be(new LogRestoreCheck(LogRestoreProblem.None, 12, Contact(11).QsoDateOn));
        restore.IsPending.Should().BeTrue();
        File.ReadAllBytes(backup).Should().Equal(before);
        File.Exists(backup + "-wal").Should().BeFalse();
        File.Exists(backup + "-shm").Should().BeFalse();
    }

    [Fact]
    public void Stage_MissingFile_MissingAndNothingStaged()
    {
        var restore = new LogRestore(LogPath);

        restore.Stage(Path.Combine(_dir, "gone.db"), Now).Problem.Should().Be(LogRestoreProblem.Missing);

        restore.IsPending.Should().BeFalse();
    }

    [Fact]
    public void Stage_NotADatabase_DamagedAndNothingStaged()
    {
        var file = Path.Combine(_dir, "costas-2026-12-20.db");
        File.WriteAllText(file, "this is not a database, just text that happens to be long enough to look like a header");
        var restore = new LogRestore(LogPath);

        restore.Stage(file, Now).Problem.Should().Be(LogRestoreProblem.Damaged);

        restore.IsPending.Should().BeFalse();
        Directory.EnumerateFiles(_dir, "restore-pending*").Should().BeEmpty();
    }

    [Fact]
    public void Stage_PagesOverwritten_Damaged()
    {
        var backup = Backup(400);
        var bytes = File.ReadAllBytes(backup);
        // Leave the header, wreck the pages after it.
        for (var i = 4096; i < bytes.Length; i += 7) bytes[i] = 0xA5;
        File.WriteAllBytes(backup, bytes);

        new LogRestore(LogPath).Stage(backup, Now).Problem.Should().Be(LogRestoreProblem.Damaged);
    }

    [Fact]
    public void Stage_DatabaseWithoutContacts_NotALog()
    {
        var other = Path.Combine(_dir, "other.db");
        using (var c = new SqliteConnection($"Data Source={other};Pooling=False"))
        {
            c.Open();
            c.Execute("CREATE TABLE notes (id INTEGER PRIMARY KEY, text TEXT)");
        }

        new LogRestore(LogPath).Stage(other, Now).Problem.Should().Be(LogRestoreProblem.NotALog);
    }

    [Fact]
    public void Stage_WrittenByNewerCostas_Refused()
    {
        var backup = Backup(3);
        using (var c = new SqliteConnection($"Data Source={backup};Pooling=False"))
        {
            c.Open();
            c.Execute($"PRAGMA user_version = {SqliteDatabase.LatestVersion + 1};");
        }
        var restore = new LogRestore(LogPath);

        restore.Stage(backup, Now).Problem.Should().Be(LogRestoreProblem.NewerVersion);
        restore.IsPending.Should().BeFalse();
    }

    [Fact]
    public void ApplyPending_NothingStaged_NullAndLogUntouched()
    {
        MakeLog(LogPath, 5);

        new LogRestore(LogPath).ApplyPending().Should().BeNull();

        Count(LogPath).Should().Be(5);
    }

    [Fact]
    public void ApplyPending_AfterACrash_CopyBecomesTheLogAndTheOldLogIsKeptWhole()
    {
        MakeCrashedLog(300);
        var restore = new LogRestore(LogPath);
        restore.Stage(Backup(40), Now);

        var outcome = restore.ApplyPending();

        outcome.Should().Be(new LogRestoreOutcome(true, LogRestoreProblem.None, 40, Aside));
        restore.IsPending.Should().BeFalse();
        File.Exists(LogPath + "-wal").Should().BeFalse("the old journal must not be replayed onto the copy");
        Count(LogPath).Should().Be(40);
        Count(Aside).Should().Be(300, "every contact from before, including the ones only in the journal");
    }

    [Fact]
    public void ApplyPending_NoLogYet_CopyBecomesTheLog()
    {
        var restore = new LogRestore(LogPath);
        restore.Stage(Backup(7), Now);

        restore.ApplyPending().Should().Be(new LogRestoreOutcome(true, LogRestoreProblem.None, 7, null));

        Count(LogPath).Should().Be(7);
    }

    [Fact]
    public void ApplyPending_CopyDamagedAfterStaging_DroppedAndLogUntouched()
    {
        MakeLog(LogPath, 9);
        var restore = new LogRestore(LogPath);
        restore.Stage(Backup(3), Now);
        File.WriteAllText(restore.PendingPath, "overwritten");

        restore.ApplyPending().Should().Be(new LogRestoreOutcome(false, LogRestoreProblem.Damaged, 0, null));

        restore.IsPending.Should().BeFalse();
        Count(LogPath).Should().Be(9);
        File.Exists(Aside).Should().BeFalse();
    }

    [Fact]
    public void ApplyPending_StoppedAfterLogWasSetAside_NextStartFinishes()
    {
        var restore = new LogRestore(LogPath);
        restore.Stage(Backup(4), Now);
        MakeLog(Aside, 11); // the old log already moved, the copy not yet moved in

        restore.ApplyPending().Should().Be(new LogRestoreOutcome(true, LogRestoreProblem.None, 4, Aside));

        Count(LogPath).Should().Be(4);
        Count(Aside).Should().Be(11);
    }

    [Fact]
    public void ApplyPending_KeptNameTakenByEarlierTry_KeepsBoth()
    {
        MakeLog(Aside, 11);
        MakeLog(LogPath, 2); // a new empty-ish log made after a failed try
        var restore = new LogRestore(LogPath);
        restore.Stage(Backup(4), Now);

        var outcome = restore.ApplyPending()!;

        outcome.Restored.Should().BeTrue();
        outcome.KeptAs.Should().Be(Path.Combine(_dir, "costas-before-restore-20261222-093000-2.db"));
        Count(Aside).Should().Be(11);
        Count(outcome.KeptAs!).Should().Be(2);
        Count(LogPath).Should().Be(4);
    }

    [Fact]
    public void ApplyPending_LogCannotBeMoved_PutsBackWhatMovedAndTriesAgainNextStart()
    {
        MakeCrashedLog(20);
        var restore = new LogRestore(LogPath);
        restore.Stage(Backup(4), Now);
        Directory.CreateDirectory(Aside); // the log's move fails after its journal has moved

        var outcome = restore.ApplyPending()!;

        outcome.Restored.Should().BeFalse();
        outcome.Problem.Should().Be(LogRestoreProblem.CouldNotSwap);
        outcome.Error.Should().NotBeNullOrEmpty();
        restore.IsPending.Should().BeTrue();
        File.Exists(Aside + "-wal").Should().BeFalse("the journal went back beside its log");
        Count(LogPath).Should().Be(20);

        Directory.Delete(Aside);
        restore.ApplyPending()!.Restored.Should().BeTrue();
        Count(LogPath).Should().Be(4);
        Count(Aside).Should().Be(20);
    }

    [Fact]
    public void ApplyPending_CopyFromAnOlderCostas_OpensAndIsBroughtUpToDate()
    {
        var old = Path.Combine(_dir, "costas-2025-01-01.db");
        using (var c = new SqliteConnection($"Data Source={old};Pooling=False"))
        {
            c.Open();
            var asm = typeof(SqliteDatabase).Assembly;
            using var s = asm.GetManifestResourceStream(asm.GetManifestResourceNames().Single(n => n.EndsWith("001_initial.sql", StringComparison.Ordinal)))!;
            c.Execute(new StreamReader(s).ReadToEnd());
            c.Execute("PRAGMA user_version = 1;");
            c.Execute("""
                INSERT INTO qso (profile_id, call, qso_date_on, band, mode, station_callsign, source, created_utc, modified_utc)
                VALUES ('home', 'K1ABC', '2025-01-01T00:00:00Z', '20m', 'FT8', 'W7LIT', 'local', '2025-01-01T00:00:00Z', '2025-01-01T00:00:00Z')
                """);
        }
        var restore = new LogRestore(LogPath);
        restore.Stage(old, Now).Ok.Should().BeTrue();

        restore.ApplyPending()!.Restored.Should().BeTrue();

        var db = new SqliteDatabase(LogPath);
        using (var c = db.Open()) SqliteDatabase.Version(c).Should().Be(SqliteDatabase.LatestVersion);
        new QsoRepository(db).List().Single().Call.Should().Be("K1ABC");
        db.Checkpoint();
    }

    [Fact]
    public void Cancel_Staged_NextStartLeavesTheLogAlone()
    {
        MakeLog(LogPath, 6);
        var restore = new LogRestore(LogPath);
        restore.Stage(Backup(2), Now);

        restore.Cancel();

        restore.ApplyPending().Should().BeNull();
        Count(LogPath).Should().Be(6);
    }

    [Fact]
    public void Copies_SeveralDays_NewestFirstAndOtherFilesIgnored()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "backups")).FullName;
        foreach (var name in new[] { "costas-2026-12-19.db", "costas-2026-12-21.db", "costas-2026-12-20.db", "costas-log-W7LIT.adi", "costas-old.db" })
            File.WriteAllText(Path.Combine(folder, name), "x");
        var db = new SqliteDatabase(LogPath);

        new LogBackup(db, folder).Copies().Select(c => c.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            .Should().Equal("2026-12-21", "2026-12-20", "2026-12-19");
        db.Checkpoint();
    }
}
