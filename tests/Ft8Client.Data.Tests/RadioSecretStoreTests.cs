// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.Data.Secrets;

namespace Ft8Client.Data.Tests;

public class RadioSecretStoreTests
{
    [Fact]
    public void Set_RadioLogin_KeptUnderTheRadiosOwnName()
    {
        var all = new InMemorySecretStore();
        new RadioSecretStore(all, "IC-9700").Set(SecretNames.QrzPassword, "radio");

        all.Get("Costas:radio:IC-9700:qrz-password").Should().Be("radio");
        all.Get(SecretNames.QrzPassword).Should().BeNull("the main radio's login is untouched");
    }

    [Fact]
    public void Get_TwoRadiosAndTheMainOne_EachKeepsItsOwn()
    {
        var all = new InMemorySecretStore();
        all.Set(SecretNames.QrzLogbookKey("home"), "main");
        var a = new RadioSecretStore(all, "IC-9700");
        var b = new RadioSecretStore(all, "IC-705");
        a.Set(SecretNames.QrzLogbookKey("home"), "nine");
        b.Set(SecretNames.QrzLogbookKey("home"), "seven");

        all.Get(SecretNames.QrzLogbookKey("home")).Should().Be("main");
        a.Get(SecretNames.QrzLogbookKey("home")).Should().Be("nine");
        b.Get(SecretNames.QrzLogbookKey("home")).Should().Be("seven");
    }

    [Fact]
    public void Delete_RadioLogin_OnlyThatRadios()
    {
        var all = new InMemorySecretStore();
        all.Set(SecretNames.MqttPassword, "main");
        var radio = new RadioSecretStore(all, "IC-9700");
        radio.Set(SecretNames.MqttPassword, "radio");

        radio.Delete(SecretNames.MqttPassword);

        radio.Get(SecretNames.MqttPassword).Should().BeNull();
        all.Get(SecretNames.MqttPassword).Should().Be("main");
    }

    [Fact]
    public void NameFor_NameWithoutThePrefix_StillScoped() =>
        RadioSecretStore.NameFor("IC-9700", "Ft8Client:qrz-password").Should().Be("Costas:radio:IC-9700:Ft8Client:qrz-password");

    [Fact]
    public void IsPersistent_FollowsTheStore() => new RadioSecretStore(new InMemorySecretStore(), "x").IsPersistent.Should().Be(new InMemorySecretStore().IsPersistent);
}
