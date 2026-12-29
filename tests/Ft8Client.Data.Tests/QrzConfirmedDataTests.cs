// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Dapper;
using Ft8Client.Core.Logbook;
using Ft8Client.Data.Adif;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;

namespace Ft8Client.Data.Tests;

/// <summary>QRZ's own confirmation flag and the county, which QRZ's awards need (docs/02-ui-spec.md, QRZ.com awards).</summary>
public class QrzConfirmedDataTests
{
    private static readonly DateTime T = new(2026, 10, 10, 20, 15, 0, DateTimeKind.Utc);

    private static QsoRecord Q(string call, string source = QsoSource.Local, long? logid = null, bool qrz = false) => new()
    {
        ProfileId = "home", Call = call, QsoDateOn = T, Band = "20m", Mode = "FT8", StationCallsign = "W7LIT", Source = source,
        QrzLogid = logid, QrzConfirmed = qrz, Confirmed = qrz,
    };

    private static AdifRecord R(string? status) => new()
    {
        ["call"] = "JA1AB", ["band"] = "20m", ["mode"] = "FT8", ["qso_date"] = "20261010", ["time_on"] = "201500", ["app_qrzlog_status"] = status,
    };

    [Theory]
    [InlineData("C", true)]
    [InlineData("c", true)]
    [InlineData("N", false)]
    [InlineData(null, false)]
    public void ToQso_QrzStatus_SetsQrzConfirmed(string? status, bool expected)
    {
        var q = AdifMapper.ToQso(R(status), "home", "W7LIT", QsoSource.Qrz, null)!;

        q.QrzConfirmed.Should().Be(expected);
        q.Confirmed.Should().Be(expected);
    }

    [Fact]
    public void ToQso_LotwConfirmationOnly_IsNotAQrzConfirmation()
    {
        var r = R("N");
        r["lotw_qsl_rcvd"] = "Y";

        var q = AdifMapper.ToQso(r, "home", "W7LIT", QsoSource.Qrz, null)!;

        q.QrzConfirmed.Should().BeFalse();
        q.LotwConfirmed.Should().BeTrue();
    }

    [Fact]
    public void Upsert_QrzCopyConfirmsThenWithdraws_FollowsQrz()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        repo.Upsert(Q("JA1AB", QsoSource.Qrz, 42, qrz: true));
        repo.List().Single().QrzConfirmed.Should().BeTrue();

        repo.Upsert(Q("JA1AB", QsoSource.Qrz, 42, qrz: false));

        var back = repo.List().Single();
        back.QrzConfirmed.Should().BeFalse();
        back.Confirmed.Should().BeFalse();
    }

    [Fact]
    public void Upsert_LocalContactThenConfirmedQrzCopy_TakesQrzConfirmation()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        repo.Insert(Q("JA1AB"));

        repo.Upsert(Q("JA1AB", QsoSource.Qrz, 42, qrz: true));

        repo.List().Single().QrzConfirmed.Should().BeTrue();
        repo.LogContacts("W7LIT").Single().QrzConfirmed.Should().BeTrue();
    }

    [Fact]
    public void Upsert_LotwConfirmationAfterQrz_KeepsQrzConfirmation()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        repo.Upsert(Q("JA1AB", QsoSource.Qrz, 42, qrz: true));

        repo.ApplyLotwConfirmations([Q("JA1AB", QsoSource.Lotw)]);

        var back = repo.List().Single();
        back.QrzConfirmed.Should().BeTrue();
        back.LotwConfirmed.Should().BeTrue();
    }

    [Fact]
    public void Upsert_ImportedFileWithQrzStatus_AddsTheConfirmationButNeverRemovesIt()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        repo.Insert(Q("JA1AB"));

        repo.Upsert(AdifMapper.ToQso(R("C"), "home", "W7LIT", QsoSource.Adif, null)!);
        repo.List().Single().QrzConfirmed.Should().BeTrue();

        repo.Upsert(AdifMapper.ToQso(R("N"), "home", "W7LIT", QsoSource.Adif, null)!);
        repo.List().Single().QrzConfirmed.Should().BeTrue("only QRZ's own copy can withdraw its confirmation");
    }

    [Fact]
    public void Upsert_EditedContact_StillFollowsQrzConfirmation()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        repo.Upsert(Q("JA1AB", QsoSource.Qrz, 42));
        var edited = repo.List().Single();
        edited.Comment = "edited";
        repo.SaveEdit(edited);

        repo.Upsert(Q("JA1AB", QsoSource.Qrz, 42, qrz: true));
        repo.List().Single().QrzConfirmed.Should().BeTrue();
        repo.List().Single().Comment.Should().Be("edited");

        repo.Upsert(Q("JA1AB", QsoSource.Qrz, 42, qrz: false));
        repo.List().Single().QrzConfirmed.Should().BeFalse();
    }

    [Fact]
    public void Upsert_EditedContactAndImportedQrzStatus_AddsTheConfirmation()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        repo.Insert(Q("JA1AB"));
        var edited = repo.List().Single();
        edited.Comment = "edited";
        repo.SaveEdit(edited);

        repo.Upsert(AdifMapper.ToQso(R("C"), "home", "W7LIT", QsoSource.Adif, null)!);

        repo.List().Single().QrzConfirmed.Should().BeTrue();
    }

    [Theory]
    [InlineData("<app_qrzlog_status:1>C\n", 1, true)]
    [InlineData("<APP_QRZLOG_STATUS:1>c\n", 1, true)]
    [InlineData("<app_qrzlog_status:1>C\n", 0, false)]
    [InlineData("<app_qrzlog_status:1>N\n", 1, false)]
    [InlineData("<lotw_qsl_rcvd:1>Y\n", 1, false)]
    [InlineData(null, 1, false)]
    public void Migration_StoredQrzStatus_FillsQrzConfirmed(string? field, int confirmed, bool expected)
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        var q = Q("JA1AB");
        q.RawAdif = field is null ? null : "<call:5>JA1AB\n" + field + "<eor>\n";
        repo.Insert(q);
        using var c = db.Open();
        c.Execute("UPDATE qso SET qrz_confirmed = 0, confirmed = @confirmed", new { confirmed });
        var sql = File.ReadAllText(Path.Combine(FindRepo(), "src/Ft8Client.Data/Database/Migrations/011_qrz_confirmed.sql"));
        c.Execute(sql[sql.IndexOf("UPDATE", StringComparison.Ordinal)..]);

        repo.List().Single().QrzConfirmed.Should().Be(expected);
    }

    [Fact]
    public void Open_DatabaseFromBeforeQrzConfirmed_AddsTheColumnAndFillsIt()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("ft8db").FullName, "old.db");
        // Make a version-10 database (as shipped before qrz_confirmed) holding a QRZ-confirmed and an unconfirmed contact.
        _ = new SqliteDatabase(path);
        SqliteDatabase.ReleasePool(path);
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path + ";Pooling=False"))
        {
            c.Open();
            c.Execute("ALTER TABLE qso DROP COLUMN qrz_confirmed; PRAGMA user_version = 10;");
            c.Execute("""
                INSERT INTO qso (profile_id, call, qso_date_on, band, mode, station_callsign, confirmed, source, raw_adif, created_utc, modified_utc)
                VALUES ('home', 'JA1AB', '2026-10-10 20:15:00', '20m', 'FT8', 'W7LIT', 1, 'qrz', '<call:5>JA1AB' || char(10) || '<app_qrzlog_status:1>C' || char(10) || '<eor>', '2026-10-10 20:15:00', '2026-10-10 20:15:00'),
                       ('home', 'VK2AA', '2026-10-10 21:15:00', '20m', 'FT8', 'W7LIT', 0, 'qrz', '<call:5>VK2AA' || char(10) || '<app_qrzlog_status:1>N' || char(10) || '<eor>', '2026-10-10 21:15:00', '2026-10-10 21:15:00')
                """);
        }

        var db = new SqliteDatabase(path);

        using var check = db.Open();
        SqliteDatabase.Version(check).Should().Be(SqliteDatabase.LatestVersion).And.BeGreaterThanOrEqualTo(11);
        var repo = new QsoRepository(db);
        repo.List().Should().HaveCount(2);
        repo.List().Single(q => q.Call == "JA1AB").QrzConfirmed.Should().BeTrue();
        repo.List().Single(q => q.Call == "VK2AA").QrzConfirmed.Should().BeFalse();
    }

    [Theory]
    [InlineData("<call:5>K1ABC\n<cnty:11>MT,Gallatin\n<eor>\n", "MT,Gallatin")]
    [InlineData("<call:5>K1ABC\n<CNTY:13> MT,Gallatin \n<eor>\n", "MT,Gallatin")]
    [InlineData("<call:5>K1ABC\n<eor>\n", null)]
    [InlineData("<call:5>K1ABC\n<cnty:0>\n<eor>\n", null)]
    [InlineData(null, null)]
    [InlineData("", null)]
    public void CountyOf_RawAdif_ReadsCnty(string? raw, string? expected) => QsoRepository.CountyOf(raw).Should().Be(expected);

    [Fact]
    public void LogContacts_StoredCounty_ReachesTheIndex()
    {
        var db = SqliteDatabase.InMemory(out var keep);
        using var _ = keep;
        var repo = new QsoRepository(db);
        var r = R("C");
        r["call"] = "K1ABC";
        r["cnty"] = "MT,Gallatin";
        repo.Upsert(AdifMapper.ToQso(r, "home", "W7LIT", QsoSource.Qrz, null)!);

        var c = repo.LogContacts("W7LIT").Single();

        c.County.Should().Be("MT,Gallatin");
        c.QrzConfirmed.Should().BeTrue();
    }

    private static string FindRepo()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Ft8Client.sln"))) d = d.Parent;
        return d!.FullName;
    }
}
