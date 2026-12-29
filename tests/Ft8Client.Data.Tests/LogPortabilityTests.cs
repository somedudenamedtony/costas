// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using System.Globalization;
using System.Text;
using Ft8Client.Core.Geo;
using Ft8Client.Data.Adif;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Settings;

namespace Ft8Client.Data.Tests;

/// <summary>
/// Roadmap #287: moving a log in, out and back from a backup keeps every contact once, with its confirmations, and a
/// backup restored the way the manual describes is the log you get.
/// </summary>
public sealed class LogPortabilityTests : IDisposable
{
    private static readonly CountryFile Countries = ReferenceData.LoadCountries();
    private static readonly DateTime Start = new(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Directory.CreateTempSubdirectory("ft8port").FullName;

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_dir, "*.db", SearchOption.AllDirectories)) SqliteDatabase.ReleasePool(file);
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static QsoRecord Contact(int i) => new()
    {
        ProfileId = "home", Call = "K" + i.ToString("D5", CultureInfo.InvariantCulture), Band = "20m", Mode = "FT8",
        QsoDateOn = Start.AddMinutes(i * 3), StationCallsign = "W7LIT", Gridsquare = "FN42", RstSent = "-10", RstRcvd = "-12",
    };

    private static void AddContacts(SqliteDatabase db, int from, int count)
    {
        var repo = new QsoRepository(db);
        repo.UpsertMany(Enumerable.Range(from, count).Select(Contact));
    }

    private static int CountIn(string path)
    {
        var db = new SqliteDatabase(path);
        var n = new QsoRepository(db).Count();
        db.Checkpoint();
        return n;
    }

    // A WSJT-X style log: one record per contact, every 50th logged twice in a row (the same record written again).
    private static (string Text, int Contacts, int Repeats) WsjtxStyleLog(int records)
    {
        static string F(string name, string value) => $"<{name}:{Encoding.UTF8.GetByteCount(value)}>{value} ";
        var sb = new StringBuilder("WSJT-X ADIF Export<eoh>\n");
        string? last = null;
        int contacts = 0, repeats = 0;
        for (var i = 0; i < records; i++)
        {
            if (last is not null && i % 50 == 0)
            {
                sb.Append(last);
                repeats++;
                continue;
            }
            var t = Start.AddMinutes(contacts * 3);
            last = F("call", "W" + contacts.ToString("D5", CultureInfo.InvariantCulture)) + F("gridsquare", "DM79") + F("mode", "FT8")
                + F("rst_sent", "-08") + F("rst_rcvd", "-14") + F("qso_date", t.ToString("yyyyMMdd", CultureInfo.InvariantCulture))
                + F("time_on", t.ToString("HHmmss", CultureInfo.InvariantCulture)) + F("band", contacts % 2 == 0 ? "20m" : "40m")
                + F("freq", contacts % 2 == 0 ? "14.075500" : "7.075500") + F("station_callsign", "W7LIT") + F("my_gridsquare", "DN40DD") + "<eor>\n";
            sb.Append(last);
            contacts++;
        }
        return (sb.ToString(), contacts, repeats);
    }

    [Fact]
    public void Checkpoint_AfterWrites_DatabaseFileAloneHoldsEveryContact()
    {
        var path = Path.Combine(_dir, "costas.db");
        var db = new SqliteDatabase(path);
        AddContacts(db, 0, 300);

        db.Checkpoint();

        var wal = new FileInfo(path + "-wal");
        (!wal.Exists || wal.Length == 0).Should().BeTrue("nothing may be left only in the journal");
        var copy = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, "copy")).FullName, "costas.db");
        File.Copy(path, copy);
        CountIn(copy).Should().Be(300);
    }

    [Fact]
    public void Checkpoint_ThenMoreWrites_StillLogged()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "costas.db"));
        AddContacts(db, 0, 5);
        db.Checkpoint();

        AddContacts(db, 5, 5);

        new QsoRepository(db).Count().Should().Be(10);
    }

    [Fact]
    public void Restore_BackupCopiedInAfterCleanExit_LogIsTheBackup()
    {
        var path = Path.Combine(_dir, "costas.db");
        var db = new SqliteDatabase(path);
        AddContacts(db, 0, 200);
        var backup = new LogBackup(db, Path.Combine(_dir, "backups")).Run(Start.AddDays(1));
        AddContacts(db, 200, 2000);
        var repo = new QsoRepository(db);
        foreach (var q in repo.List().Take(50)) repo.Delete(q.Id);
        db.Checkpoint(); // as Costas does on exit

        // The manual's steps: keep the current log under another name, copy the backup in as costas.db.
        File.Move(path, Path.Combine(_dir, "costas-kept.db"));
        File.Copy(backup, path);

        CountIn(path).Should().Be(200, "the restored log is the backup, not the backup with the old journal replayed on it");
        CountIn(Path.Combine(_dir, "costas-kept.db")).Should().Be(2150, "the log kept aside is whole");
    }

    [Fact]
    public void Backup_ConfirmedEditedAndDeletedContacts_CopyKeepsThemAsTheyWere()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "costas.db"));
        var repo = new QsoRepository(db);
        var lotw = repo.Insert(Contact(1));
        var both = repo.Insert(Contact(2));
        var edited = repo.Insert(Contact(3));
        var gone = repo.Insert(Contact(4));
        var l = repo.Get(lotw)!;
        l.LotwConfirmed = true; l.Confirmed = true; l.LotwUploadState = UploadState.Uploaded;
        repo.Update(l);
        var b = repo.Get(both)!;
        b.EqslConfirmed = true; b.Confirmed = true; b.QrzLogid = 987654; b.UploadState = UploadState.Uploaded;
        repo.Update(b);
        var e = repo.Get(edited)!;
        e.Gridsquare = "EM12";
        repo.SaveEdit(e);
        repo.Delete(gone);

        var copy = new LogBackup(db, Path.Combine(_dir, "backups")).Run(Start.AddDays(1));
        var restored = new QsoRepository(new SqliteDatabase(copy));

        restored.Get(lotw).Should().BeEquivalentTo(repo.Get(lotw));
        restored.Get(both).Should().BeEquivalentTo(repo.Get(both));
        restored.Get(edited)!.EditedUtc.Should().NotBeNull();
        restored.Get(edited)!.Gridsquare.Should().Be("EM12");
        restored.Get(gone).Should().BeNull();
        var syncCopy = Contact(4);
        syncCopy.Source = QsoSource.Qrz;
        restored.UpsertMany([syncCopy]).Inserted.Should().Be(0, "a contact deleted before the backup stays deleted after a restore");
        restored.Count().Should().Be(3);
    }

    [Fact]
    public void Backup_SettingsWithTwoProfiles_CopyLoadsBothProfiles()
    {
        var settingsPath = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(settingsPath);
        var s = new AppSettings
        {
            ActiveProfile = "portable",
            Profiles =
            [
                new StationProfile { Id = "home", Name = "Home", Callsign = "W7LIT", Grid = "DN40DD", PowerWatts = 50 },
                new StationProfile { Id = "portable", Name = "Park", Callsign = "W7LIT/P", Grid = "DN41", PowerWatts = 10 },
            ],
        };
        store.Save(s);
        var db = new SqliteDatabase(Path.Combine(_dir, "costas.db"));

        new LogBackup(db, Path.Combine(_dir, "backups"), settingsPath).Run(Start.AddDays(1));

        var copy = new SettingsStore(Path.Combine(_dir, "backups", "settings-2024-03-02.json")).Load();
        copy.ActiveProfile.Should().Be("portable");
        copy.Profiles.Select(p => (p.Id, p.Callsign, p.Grid, p.PowerWatts))
            .Should().Equal(("home", "W7LIT", "DN40DD", 50), ("portable", "W7LIT/P", "DN41", 10));
    }

    [Fact]
    public void Import_LargeWsjtxLogWithRepeatedRecords_EachContactOnce()
    {
        var (text, contacts, repeats) = WsjtxStyleLog(5000);
        var file = Path.Combine(_dir, "wsjtx_log.adi");
        File.WriteAllText(file, text);
        var repo = new QsoRepository(new SqliteDatabase(Path.Combine(_dir, "costas.db")));

        var first = Wsjtx.WsjtxLogImporter.Import(repo, file, "home", "W7LIT", Countries);
        var again = Wsjtx.WsjtxLogImporter.Import(repo, file, "home", "W7LIT", Countries);

        first.Should().Be(new AdifImportResult(contacts, repeats, 0));
        again.Should().Be(new AdifImportResult(0, contacts + repeats, 0));
        repo.Count().Should().Be(contacts);
    }

    [Fact]
    public void Export_LargeLogIntoAnEmptyLog_SameContactsBack()
    {
        var source = new QsoRepository(new SqliteDatabase(Path.Combine(_dir, "costas.db")));
        source.UpsertMany(Enumerable.Range(0, 3000).Select(i =>
        {
            var q = Contact(i);
            q.Band = (i % 3) switch { 0 => "20m", 1 => "40m", _ => "15m" };
            q.Mode = i % 4 == 0 ? "MFSK" : "FT8";
            q.Submode = i % 4 == 0 ? "FT4" : null;
            q.LotwConfirmed = q.Confirmed = i % 7 == 0;
            return q;
        }));
        var group = AdifLogExport.ByStation(source.List()).Single();
        var text = AdifLogExport.Document(group, Start.AddYears(1), "export");
        var target = new QsoRepository(new SqliteDatabase(Path.Combine(_dir, "other.db")));

        var r = AdifImporter.Import(target, text, "home", "W7LIT", Countries);

        r.Should().Be(new AdifImportResult(3000, 0, 0));
        static (string, string, string, string?, DateTime, bool) Key(QsoRecord q) => (q.Call, q.Band, q.Mode, q.Submode, q.QsoDateOn, q.LotwConfirmed);
        target.List().Select(Key).Should().BeEquivalentTo(source.List().Select(Key));
    }
}
