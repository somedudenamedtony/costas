// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Avalonia.Headless;
using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.Data;
using Ft8Client.Data.Database;
using Ft8Client.Data.Radios;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

/// <summary>Costas started for a second radio (<c>--radio</c>) runs from that radio's own folder.</summary>
public sealed class RadioWindowHostTests
{
    private static string Prepare(string? radio)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-radio-host-" + Guid.NewGuid());
        var root = new RadioFolders(dir).RootFor(radio);
        Directory.CreateDirectory(root);
        var settings = new AppSettings { SetupComplete = true };
        settings.Profile.Callsign = "W7LIT";
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        new SettingsStore(new AppPaths(root).Settings).Save(settings);
        return dir;
    }

    private static async Task WithHostAsync(string dir, CommandLine args, Func<AppHost, Task> test)
    {
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir) with { Radio = args.Radio, Secrets = args.Secrets ?? new InMemorySecretStore() });
            database = host.Database;
            await test(host);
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
    public async Task StartAsync_Radio_RunsFromItsOwnFolderWithItsOwnLogins()
    {
        var dir = Prepare("IC-9700");
        var all = new InMemorySecretStore();
        all.Set(SecretNames.QrzPassword, "main");
        await WithHostAsync(dir, new CommandLine { Radio = "IC-9700", Secrets = all }, host =>
        {
            host.Paths.Root.Should().Be(Path.Combine(dir, "radios", "IC-9700"));
            host.RadioName.Should().Be("IC-9700");
            host.Settings.Current.Profile.Callsign.Should().Be("W7LIT");
            host.Secrets.Should().BeOfType<RadioSecretStore>();
            host.Secrets.Get(SecretNames.QrzPassword).Should().BeNull("the main radio's login is not this radio's");
            host.PlatformSecrets.Should().BeSameAs(all);
            File.Exists(Path.Combine(host.Paths.Root, "costas.db")).Should().BeTrue();
            File.Exists(Path.Combine(dir, "costas.db")).Should().BeFalse("the main radio's log is untouched");
            SingleInstance.IsHeld(host.Paths.Root).Should().BeTrue();
            SingleInstance.IsHeld(dir).Should().BeFalse("the main radio can still start");
            host.Updates.RestartArgs.Should().Equal("--home", dir, "--radio", "IC-9700");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task StartAsync_RadioInOtherLetterCase_OpensTheRadioThatIsThere()
    {
        var dir = Prepare("IC-9700");
        await WithHostAsync(dir, new CommandLine { Radio = "ic-9700" }, host =>
        {
            host.RadioName.Should().Be("IC-9700");
            host.Paths.Root.Should().Be(Path.Combine(dir, "radios", "IC-9700"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task StartAsync_MainRadio_PlainLoginsAndMainFolder()
    {
        var dir = Prepare(null);
        await WithHostAsync(dir, new CommandLine(), host =>
        {
            host.RadioName.Should().BeNull();
            host.Paths.Root.Should().Be(dir);
            host.Secrets.Should().BeOfType<InMemorySecretStore>();
            host.Updates.RestartArgs.Should().Equal("--home", dir);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task StartAsync_RadioNameNotAllowed_RefusedBeforeAnythingOpens()
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-radio-host-" + Guid.NewGuid());

        var act = () => AppHost.StartAsync(TestHost.Args(dir) with { Radio = "../escape" });

        await act.Should().ThrowAsync<RadioNameException>();
        Directory.Exists(Path.Combine(dir, "radios")).Should().BeFalse();
    }

    [Fact]
    public async Task Title_Radio_NamesIt()
    {
        var dir = Prepare("IC-9700");
        await WithHostAsync(dir, new CommandLine { Radio = "IC-9700" }, async host =>
        {
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(RadioWindowHostTests).Assembly);
            await session.DispatchThenStop(host, () =>
            {
                new MainViewModel(host).Title.Should().Contain("IC-9700");
            }, CancellationToken.None);
        });
    }
}
