// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Headless;
using Ft8Client.App.ViewModels;
using Ft8Client.Data.Database;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

/// <summary>The Callsign lookup page: free by default, QRZ only with a login, HamQTH login kept in the secret store.</summary>
public class CallsignLookupSettingsTests
{
    [Fact]
    public Task NewStation_ShowsFreeLookupAndSavingLeavesItUnchosen() => WithSettings(null, (host, vm, _) =>
    {
        vm.LookupFree.Should().BeTrue();
        vm.LookupQrz.Should().BeFalse();
        vm.LookupOff.Should().BeFalse();

        vm.ApplyCommand.Execute(null);

        vm.Message.Should().BeEmpty();
        host.Settings.Current.Lookup.Source.Should().BeNull("nothing was changed, so an older QRZ login would still be followed");
        host.Qrz.EffectiveSource().Should().Be(CallsignLookupOptions.Free);
    });

    [Fact]
    public Task StationWithQrzLogin_ShowsQrzPicked() => WithSettings(("user", "pass"), (host, vm, _) =>
    {
        vm.LookupQrz.Should().BeTrue("a station that already looked up on QRZ keeps it");
        vm.QrzUser.Should().Be("user");
    });

    [Fact]
    public Task QrzPickedWithoutLogin_RefusedWithReason() => WithSettings(null, (host, vm, _) =>
    {
        vm.LookupFree = false;
        vm.LookupQrz = true;

        vm.ApplyCommand.Execute(null);

        vm.Message.Should().Contain("QRZ username and password");
        vm.SelectedPage.Should().Be(SettingsViewModel.LookupPage);
        host.Settings.Current.Lookup.Source.Should().BeNull("nothing was saved");
    });

    [Fact]
    public Task HamQthLoginAndOff_SavedWhereTheyBelong() => WithSettings(null, (host, vm, dir) =>
    {
        vm.HamQthUser = " ok1test ";
        vm.HamQthPassword = " secret ";
        vm.ApplyCommand.Execute(null);

        host.Secrets.Get(SecretNames.HamQthUsername).Should().Be("OK1TEST");
        host.Secrets.Get(SecretNames.HamQthPassword).Should().Be("secret");
        File.ReadAllText(Path.Combine(dir, "settings.json")).Should().NotContain("secret", "passwords never go in the settings file");

        vm.LookupFree = false;
        vm.LookupOff = true;
        vm.ApplyCommand.Execute(null);
        host.Settings.Current.Lookup.Source.Should().Be(CallsignLookupOptions.Off);
        host.Qrz.EffectiveSource().Should().Be(CallsignLookupOptions.Off);

        vm.HamQthUser = string.Empty;
        vm.HamQthPassword = string.Empty;
        vm.ApplyCommand.Execute(null);
        host.Secrets.Get(SecretNames.HamQthPassword).Should().BeNull("a cleared box removes the saved login");
    });

    [Fact]
    public Task TestHamQth_NoLogin_AsksForOne() => WithSettings(null, (_, vm, _) =>
    {
        vm.TestHamQthCommand.Execute(null);
        vm.HamQthStatus.Should().Be("Enter your HamQTH callsign and password, or an API key, first.");
    });

    private static async Task WithSettings((string User, string Password)? qrz, Action<AppHost, SettingsViewModel, string> test)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-lookup-settings-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
        settings.Profile.Callsign = "N0CALL";
        settings.Profile.Grid = "DN40";
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        var secrets = new InMemorySecretStore();
        if (qrz is { } q)
        {
            secrets.Set(SecretNames.QrzUsername, q.User);
            secrets.Set(SecretNames.QrzPassword, q.Password);
        }
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir, secrets));
            database = host.Database;
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CallsignLookupSettingsTests).Assembly);
            await session.DispatchThenStop(host, () => test(host, new SettingsViewModel(host), dir), CancellationToken.None);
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
}
