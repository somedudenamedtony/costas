// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.Data.Radios;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;

namespace Ft8Client.Data.Tests;

public sealed class RadioMakerTests : IDisposable
{
    private readonly string _base = Directory.CreateTempSubdirectory("costas-maker-").FullName;

    public void Dispose() => Directory.Delete(_base, true);

    private RadioFolders Folders => new(_base);

    private static AppSettings Load(string root) => new SettingsStore(new AppPaths(root).Settings).Load();

    private static AppSettings Station()
    {
        var s = new AppSettings { SetupComplete = true };
        s.Profile.Callsign = "W7LIT";
        s.Profile.Grid = "DN40";
        s.Profile.Rig.Model = 3073;
        s.Profile.Rig.Port = "COM3";
        s.Profile.Audio.InputName = "USB Audio CODEC";
        s.Profile.Audio.TxGainByBand["20m"] = -12;
        s.Profiles.Add(new StationProfile { Id = "portable", Name = "Portable", Callsign = "W7LIT/P" });
        s.Profiles[1].Rig.Model = 1035;
        s.Window.Width = 900;
        s.Remote.Enabled = true;
        s.Mqtt.StationId = "w7lit";
        s.Mqtt.ClientId = "costas-1234";
        s.Remote.Users.Add(new RemoteUser { Username = "tony" });
        return s;
    }

    [Fact]
    public void Create_Fresh_DefaultsWithItsOwnPorts()
    {
        var root = RadioMaker.Create(Folders, "IC-9700");

        root.Should().Be(Path.Combine(_base, "radios", "IC-9700"));
        var s = Load(root);
        s.SetupComplete.Should().BeFalse("the setup guide asks for this radio's station and devices");
        s.Profile.Callsign.Should().BeEmpty();
        s.Remote.Port.Should().Be(8074, "the main radio keeps 8073");
        s.CatShare.Port.Should().Be(4533, "the main radio keeps 4532");
    }

    [Fact]
    public void Create_FromThisWindow_KeepsTheStationAndStartsTheRadioFresh()
    {
        var root = RadioMaker.Create(Folders, "IC-9700", Station());

        var s = Load(root);
        s.Profile.Callsign.Should().Be("W7LIT");
        s.Profile.Grid.Should().Be("DN40");
        s.Profiles.Should().HaveCount(2);
        s.Profiles.Should().OnlyContain(p => p.Rig.Model == null && p.Rig.Port == null, "this window's radio is not the new one");
        s.Profile.Audio.InputName.Should().BeNull();
        s.Profile.Audio.TxGainByBand.Should().BeEmpty("transmit levels belong to the radio");
        s.Window.Width.Should().Be(new WindowOptions().Width);
        s.SetupComplete.Should().BeFalse();
        s.Remote.Enabled.Should().BeTrue();
        s.Remote.Port.Should().Be(8074);
    }

    [Fact]
    public void Create_FromThisWindow_GivesMqttItsOwnIds()
    {
        var s = Load(RadioMaker.Create(Folders, "IC-9700", Station()));

        s.Mqtt.StationId.Should().Be("w7lit_ic_9700", "two windows on one id would overwrite each other's sensors");
        s.Mqtt.ClientId.Should().BeEmpty("a new one is made at start");
    }

    [Fact]
    public void Create_FromThisWindow_DoesNotChangeTheSettingsGiven()
    {
        var mine = Station();
        RadioMaker.Create(Folders, "IC-9700", mine);

        mine.Profile.Rig.Model.Should().Be(3073);
        mine.Mqtt.StationId.Should().Be("w7lit");
    }

    [Fact]
    public void Create_FromThisWindow_CopiesTheLoginsToTheNewRadio()
    {
        var all = new InMemorySecretStore();
        var station = Station();
        all.Set(SecretNames.QrzUsername, "w7lit");
        all.Set(SecretNames.QrzLogbookKey("portable"), "key-p");
        all.Set(SecretNames.RemotePassword(station.Remote.Users[0].Id), "hash");
        all.Set("Costas:unrelated", "x");

        RadioMaker.Create(Folders, "IC-9700", station, all, new RadioSecretStore(all, "IC-9700"));

        var radio = new RadioSecretStore(all, "IC-9700");
        radio.Get(SecretNames.QrzUsername).Should().Be("w7lit");
        radio.Get(SecretNames.QrzLogbookKey("portable")).Should().Be("key-p");
        radio.Get(SecretNames.RemotePassword(station.Remote.Users[0].Id)).Should().Be("hash");
        radio.Get("Costas:unrelated").Should().BeNull("only the logins the settings use come across");
        radio.Get(SecretNames.QrzPassword).Should().BeNull("there was none to copy");
    }

    [Fact]
    public void Create_Fresh_CopiesNoLogins()
    {
        var all = new InMemorySecretStore();
        all.Set(SecretNames.QrzUsername, "w7lit");

        RadioMaker.Create(Folders, "IC-9700", null, all, new RadioSecretStore(all, "IC-9700"));

        new RadioSecretStore(all, "IC-9700").Get(SecretNames.QrzUsername).Should().BeNull();
    }

    [Fact]
    public void Create_LoginThatCannotBeRead_RadioMadeAnyway()
    {
        var root = RadioMaker.Create(Folders, "IC-9700", Station(), new BrokenStore(), new InMemorySecretStore());

        File.Exists(new AppPaths(root).Settings).Should().BeTrue();
    }

    [Fact]
    public void Create_ThirdRadio_TakesTheNextFreePorts()
    {
        RadioMaker.Create(Folders, "IC-9700");

        var s = Load(RadioMaker.Create(Folders, "IC-705"));

        s.Remote.Port.Should().Be(8075);
        s.CatShare.Port.Should().Be(4534);
    }

    [Fact]
    public void Create_MainOnAnotherPort_DefaultIsFree()
    {
        var main = new AppSettings();
        main.Remote.Port = 9000;
        new SettingsStore(new AppPaths(_base).Settings).Save(main);

        Load(RadioMaker.Create(Folders, "IC-9700")).Remote.Port.Should().Be(8073);
    }

    [Fact]
    public void Create_NameTakenInOtherLetterCase_Refused()
    {
        RadioMaker.Create(Folders, "IC-9700");

        var act = () => RadioMaker.Create(Folders, "ic-9700");

        act.Should().Throw<InvalidOperationException>().WithMessage("*IC-9700*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("../main")]
    [InlineData("NUL")]
    public void Create_NameNotAllowed_RefusedAndNothingMade(string name)
    {
        var act = () => RadioMaker.Create(Folders, name);

        act.Should().Throw<ArgumentException>();
        Folders.List().Should().BeEmpty();
    }

    [Fact]
    public void LoginNames_EveryProfileAndRemoteUser()
    {
        var s = Station();

        var names = RadioMaker.LoginNames(s).ToList();

        names.Should().Contain([SecretNames.QrzLogbookKey("home"), SecretNames.QrzLogbookKey("portable"), SecretNames.QrzPassword,
            SecretNames.MqttPassword, SecretNames.RemotePassword(s.Remote.Users[0].Id)]);
        names.Should().OnlyHaveUniqueItems();
    }

    private sealed class BrokenStore : ISecretStore
    {
        public bool IsPersistent => true;

        public string? Get(string name) => throw new InvalidOperationException("locked");

        public void Set(string name, string value) => throw new InvalidOperationException("locked");

        public void Delete(string name) => throw new InvalidOperationException("locked");
    }
}
