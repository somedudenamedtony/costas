// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.App.Services;

namespace Ft8Client.App.Tests;

public sealed class RadioReopenListTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 17, 15, 0, 0, DateTimeKind.Utc);
    private readonly string _base = Directory.CreateTempSubdirectory("costas-reopen-").FullName;

    public void Dispose() => Directory.Delete(_base, true);

    [Fact]
    public void Take_Saved_GivesThemOnceLeavingOutSelf()
    {
        RadioReopenList.Save(_base, [null, "IC-705", "IC-9700"], Now);

        RadioReopenList.Take(_base, "ic-9700", Now.AddMinutes(1)).Should().Equal(null, "IC-705");
        RadioReopenList.Take(_base, "ic-9700", Now.AddMinutes(1)).Should().BeEmpty("the list is read once");
    }

    [Fact]
    public void Take_MainRadioIsSelf_LeftOut()
    {
        RadioReopenList.Save(_base, [null, "IC-705"], Now);

        RadioReopenList.Take(_base, null, Now).Should().Equal("IC-705");
    }

    [Fact]
    public void Take_TooOld_EmptyAndRemoved()
    {
        RadioReopenList.Save(_base, ["IC-705"], Now);

        RadioReopenList.Take(_base, null, Now + RadioReopenList.MaxAge + TimeSpan.FromSeconds(1)).Should().BeEmpty("an update that never finished");
        File.Exists(Path.Combine(_base, RadioReopenList.FileName)).Should().BeFalse();
    }

    [Fact]
    public void Take_FromTheFuture_Empty()
    {
        RadioReopenList.Save(_base, ["IC-705"], Now.AddHours(1));

        RadioReopenList.Take(_base, null, Now).Should().BeEmpty();
    }

    [Fact]
    public void Take_Unreadable_EmptyAndRemoved()
    {
        File.WriteAllText(Path.Combine(_base, RadioReopenList.FileName), "{not json");

        RadioReopenList.Take(_base, null, Now).Should().BeEmpty();
        File.Exists(Path.Combine(_base, RadioReopenList.FileName)).Should().BeFalse();
    }

    [Fact]
    public void Take_NameNotAllowed_LeftOut()
    {
        File.WriteAllText(Path.Combine(_base, RadioReopenList.FileName),
            "{\"At\":\"2026-12-17T15:00:00Z\",\"Radios\":[\"../x\",\"IC-705\"]}");

        RadioReopenList.Take(_base, null, Now).Should().Equal("IC-705");
    }

    [Fact]
    public void Save_Nothing_RemovesTheList()
    {
        RadioReopenList.Save(_base, ["IC-705"], Now);

        RadioReopenList.Save(_base, [], Now);

        File.Exists(Path.Combine(_base, RadioReopenList.FileName)).Should().BeFalse();
    }

    [Fact]
    public void Take_NoList_Empty() => RadioReopenList.Take(_base, null, Now).Should().BeEmpty();
}
