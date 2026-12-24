// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;
using Ft8Client.Data.Settings;

namespace Ft8Client.App.Tests;

/// <summary>Settings › Contacts › Station is busy › "Let me call a station that is in a contact or has gone quiet" (issue #342).</summary>
public class SettingsMapperCallBusyTests
{
    [Fact]
    public void ToConfig_DefaultSettings_CallBusyStationsOn() =>
        SettingsMapper.ToConfig(new AppSettings()).Contact.CallBusyStations.Should().BeTrue();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToConfig_CallBusyStations_Mapped(bool on)
    {
        var s = new AppSettings();
        s.Operating.CallBusyStations = on;

        SettingsMapper.ToConfig(s).Contact.CallBusyStations.Should().Be(on);
    }

    [Fact]
    public void ToConfig_CallBusyStationsOff_KeepCallingIsSeparate()
    {
        var s = new AppSettings();
        s.Operating.CallBusyStations = false;
        s.Operating.KeepCallingWhenBusy = true;

        var c = SettingsMapper.ToConfig(s).Contact;
        c.CallBusyStations.Should().BeFalse();
        c.KeepCallingWhenBusy.Should().BeTrue();
    }
}
