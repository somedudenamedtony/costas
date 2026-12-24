// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;
using Ft8Client.Data.Database;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

public class NewSettingsTests
{
    [Fact]
    public void Ids_EachName_ListedOnceAndNotBlank()
    {
        NewSettings.Ids.Should().OnlyHaveUniqueItems();
        NewSettings.Ids.Should().NotContain(id => string.IsNullOrWhiteSpace(id));
    }

    [Fact]
    public void Baseline_NewInstall_EverythingCountsAsSeen()
    {
        NewSettings.Baseline(new AppSettings { SetupComplete = false }, ["a", "b", "a"]).Should().Equal("a", "b");
    }

    [Fact]
    public void Baseline_FileFromBeforeTheDots_NothingSeen()
    {
        NewSettings.Baseline(new AppSettings { SetupComplete = true }, ["a", "b"]).Should().BeEmpty();
    }

    [Fact]
    public void Unseen_SomeSeen_ListsTheRestOnce()
    {
        var s = new AppSettings { SeenNewSettings = ["a"] };
        NewSettings.Unseen(s, ["a", "b", "c", "b"]).Should().Equal("b", "c");
    }

    [Fact]
    public void Unseen_CaseDiffers_NotTheSameName()
    {
        var s = new AppSettings { SeenNewSettings = ["Log-Restore"] };
        NewSettings.Unseen(s, ["log-restore"]).Should().Equal("log-restore");
    }

    [Fact]
    public void Unseen_NoSeenListYet_NoDots()
    {
        // Before start-up fills the list in, nothing is shown as new rather than everything.
        NewSettings.Unseen(new AppSettings { SeenNewSettings = null }, ["a"]).Should().BeEmpty();
        NewSettings.AnyUnseen(new AppSettings { SeenNewSettings = null }).Should().BeFalse();
    }

    [Fact]
    public void AnyUnseen_AllCatalogueSeen_False()
    {
        NewSettings.AnyUnseen(new AppSettings { SeenNewSettings = [.. NewSettings.Ids] }).Should().BeFalse();
        NewSettings.AnyUnseen(new AppSettings { SeenNewSettings = [] }).Should().Be(NewSettings.Ids.Count > 0);
    }

    [Fact]
    public void MarkSeen_NewNames_AddedInOrderWithoutRepeats()
    {
        var s = new AppSettings { SeenNewSettings = ["a"] };
        NewSettings.MarkSeen(s, ["b", "a", "c", "b", " ", ""]).Should().BeTrue();
        s.SeenNewSettings.Should().Equal("a", "b", "c");
    }

    [Fact]
    public void MarkSeen_NothingNew_FalseAndListUnchanged()
    {
        var s = new AppSettings { SeenNewSettings = ["a"] };
        NewSettings.MarkSeen(s, ["a"]).Should().BeFalse();
        NewSettings.MarkSeen(s, []).Should().BeFalse();
        s.SeenNewSettings.Should().Equal("a");
    }

    [Fact]
    public void MarkSeen_NoListYet_StartsOne()
    {
        var s = new AppSettings { SeenNewSettings = null };
        NewSettings.MarkSeen(s, ["a"]).Should().BeTrue();
        s.SeenNewSettings.Should().Equal("a");
    }

    [Fact]
    public void SettingsStore_SeenList_SurvivesSaveAndLoad()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-newsettings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            store.Save(new AppSettings { SeenNewSettings = ["log-restore", "other"] });
            store.Load().SeenNewSettings.Should().Equal("log-restore", "other");

            // A file written before the dots existed has no list at all.
            File.WriteAllText(store.Path, """{ "schema": 5, "setupComplete": true }""");
            store.Load().SeenNewSettings.Should().BeNull();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_NoSeenList_NewInstallSeesNothingNewUpgradeSeesEverything(bool setupComplete)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-newsettings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = Quiet(new AppSettings { SetupComplete = setupComplete, SeenNewSettings = null });
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var s = host.Settings.Current;
            if (setupComplete)
            {
                s.SeenNewSettings.Should().BeEmpty("someone updating from a version before the dots has seen none of them");
                NewSettings.AnyUnseen(s).Should().Be(NewSettings.Ids.Count > 0);
            }
            else
            {
                s.SeenNewSettings.Should().BeEquivalentTo(NewSettings.Ids, "a new install has nothing new to point at");
                NewSettings.AnyUnseen(s).Should().BeFalse();
            }
        }
        finally
        {
            ClearPool(database);
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }

    [Fact]
    public async Task StartAsync_SeenListSaved_KeptAsItIs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-newsettings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(Quiet(new AppSettings { SetupComplete = false, SeenNewSettings = ["gone-name"] }));
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            // A list already saved is never reset, even with setup unfinished: what is new since it was saved stays new.
            host.Settings.Current.SeenNewSettings.Should().Equal("gone-name");
        }
        finally
        {
            ClearPool(database);
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }

    internal static AppSettings Quiet(AppSettings settings)
    {
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        return settings;
    }

    internal static void ClearPool(SqliteDatabase? database)
    {
        if (database is null) return;
        using var connection = database.Open();
        SqliteConnection.ClearPool(connection);
    }
}
