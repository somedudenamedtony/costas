// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Database;
using Ft8Client.Data.Log;

namespace Ft8Client.Data.Tests;

/// <summary>FT2 contacts, logged as MFSK/FT2 (ADIF 3.1.7) or as plain FT2 by other loggers, in the log filters.</summary>
public class LogFilterFt2Tests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static QsoRepository Seeded(out IDisposable keep)
    {
        var db = SqliteDatabase.InMemory(out var k);
        keep = k;
        var repo = new QsoRepository(db);
        QsoRecord Q(string call, string mode, string? submode, int day) => new()
        {
            Call = call, Band = "20m", Mode = mode, Submode = submode, QsoDateOn = T0.AddDays(day), StationCallsign = "N0CALL",
        };
        repo.Insert(Q("K1ABC", "FT8", null, 0));
        repo.Insert(Q("K2ABC", "MFSK", "FT4", 1));
        repo.Insert(Q("K3ABC", "MFSK", "FT2", 2));
        repo.Insert(Q("K4ABC", "FT2", null, 3));
        repo.Insert(Q("K5ABC", "mfsk", "ft2", 4));
        repo.Insert(Q("K6ABC", "MFSK", "JS8", 5));
        return repo;
    }

    [Fact]
    public void List_Ft2Filter_MatchesMfskSubmodeAndPlainFt2Only()
    {
        var repo = Seeded(out var keep);
        using var _ = keep;

        repo.List(new LogFilter(ModeKey: "FT2")).Select(q => q.Call).Should().BeEquivalentTo(["K3ABC", "K4ABC", "K5ABC"]);
    }

    [Fact]
    public void List_Ft4Filter_LeavesOutFt2()
    {
        var repo = Seeded(out var keep);
        using var _ = keep;

        repo.List(new LogFilter(ModeKey: "FT4")).Select(q => q.Call).Should().Equal("K2ABC");
    }

    [Fact]
    public void List_MfskFilter_OnlyTheOtherMfskModes()
    {
        var repo = Seeded(out var keep);
        using var _ = keep;

        repo.List(new LogFilter(ModeKey: "MFSK")).Select(q => q.Call).Should().Equal("K6ABC");
    }

    [Fact]
    public void Totals_Ft2Filter_CountsFt2Contacts()
    {
        var repo = Seeded(out var keep);
        using var _ = keep;

        repo.Totals(new LogFilter(ModeKey: "FT2")).Contacts.Should().Be(3);
    }
}
