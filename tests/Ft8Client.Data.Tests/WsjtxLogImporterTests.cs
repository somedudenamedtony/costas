// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Geo;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Wsjtx;

namespace Ft8Client.Data.Tests;

public sealed class WsjtxLogImporterTests : IDisposable
{
    private static readonly CountryFile Countries = ReferenceData.LoadCountries();
    private static string Log => Path.Combine(TestPaths.Samples, "adif", "wsjtx_log.adi");
    private readonly Microsoft.Data.Sqlite.SqliteConnection _keep;
    private readonly QsoRepository _repo;

    public WsjtxLogImporterTests()
    {
        var db = SqliteDatabase.InMemory(out _keep);
        _repo = new QsoRepository(db);
    }

    public void Dispose() => _keep.Dispose();

    [Fact]
    public void Import_WsjtxLog_ContactsMarkedFromWsjtx()
    {
        var r = WsjtxLogImporter.Import(_repo, Log, "home", "W7LIT", Countries);

        r.Imported.Should().BeGreaterThan(0);
        r.Skipped.Should().BeGreaterThan(0, "the sample has a record with no call");
        _repo.List().Should().OnlyContain(q => q.Source == QsoSource.Wsjtx);
    }

    [Fact]
    public void PendingLotw_MovedInContacts_NeverIncluded()
    {
        WsjtxLogImporter.Import(_repo, Log, "home", "W7LIT", Countries);
        var local = _repo.Insert(new QsoRecord
        {
            ProfileId = "home", Call = "VK4ABC", QsoDateOn = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), Band = "20m", Mode = "FT8",
            StationCallsign = "W7LIT", Source = QsoSource.Local,
        });

        _repo.PendingLotw("W7LIT").Select(q => q.Id).Should().Equal(local);
    }

    [Fact]
    public void Import_Twice_NothingAddedTwice()
    {
        var first = WsjtxLogImporter.Import(_repo, Log, "home", "W7LIT", Countries);
        var second = WsjtxLogImporter.Import(_repo, Log, "home", "W7LIT", Countries);
        second.Imported.Should().Be(0);
        second.Merged.Should().Be(first.Imported + first.Merged);
        _repo.Count().Should().Be(first.Imported);
    }

    [Fact]
    public void Import_AfterOperatorDeletedOne_NotBroughtBack()
    {
        WsjtxLogImporter.Import(_repo, Log, "home", "W7LIT", Countries);
        var gone = _repo.List().First();
        _repo.Delete(gone.Id);

        WsjtxLogImporter.Import(_repo, Log, "home", "W7LIT", Countries).Imported.Should().Be(0);

        _repo.List().Should().NotContain(q => q.Call == gone.Call && q.QsoDateOn == gone.QsoDateOn);
    }

    [Fact]
    public void Import_SameContactAlreadyLoggedInCostas_KeptAsCostasContact()
    {
        var mine = _repo.Insert(new QsoRecord
        {
            ProfileId = "home", Call = "JA1QRS", QsoDateOn = new DateTime(2024, 1, 4, 2, 53, 45, DateTimeKind.Utc), Band = "20m", Mode = "FT8",
            StationCallsign = "W7LIT", Source = QsoSource.Local,
        });

        WsjtxLogImporter.Import(_repo, Log, "home", "W7LIT", Countries);

        _repo.Get(mine)!.Source.Should().Be(QsoSource.Local);
        _repo.PendingLotw("W7LIT").Select(q => q.Id).Should().Equal(mine);
    }

    [Fact]
    public void Import_MissingFile_Throws()
    {
        var act = () => WsjtxLogImporter.Import(_repo, "/no/such/wsjtx_log.adi", "home", "W7LIT", Countries);
        act.Should().Throw<IOException>();
    }
}
