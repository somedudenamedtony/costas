// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;

namespace Ft8Client.App.Tests;

/// <summary>
/// A radio switched off and on takes its USB audio with it: the recovery pass reopens the devices when they are listed
/// again, and never swaps the output under a keyed radio.
/// </summary>
public class DeviceRecoveryRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 3, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Past = Now.AddSeconds(-1);
    private static readonly DateTime Later = Now.AddSeconds(10);
    private static Func<IEnumerable<string>> Listed(params string[] ids) => () => ids;
    private static Func<IEnumerable<string>> NotRead => () => throw new InvalidOperationException("the device list should not be read");

    [Fact]
    public void ReopenInput_StoppedAndListedAgain_Reopens()
    {
        DeviceRecoveryRules.ReopenInput("usb-codec", "usb-codec", open: true, stopped: true, Now, Past, Listed("speakers", "usb-codec")).Should().BeTrue();
    }

    [Fact]
    public void ReopenInput_ClosedAfterAFailedOpenAndListed_Reopens()
    {
        DeviceRecoveryRules.ReopenInput("usb-codec", "usb-codec", open: false, stopped: false, Now, Past, Listed("usb-codec")).Should().BeTrue();
    }

    [Fact]
    public void ReopenInput_StoppedButNotListedYet_Waits()
    {
        DeviceRecoveryRules.ReopenInput("usb-codec", "usb-codec", open: true, stopped: true, Now, Past, Listed("speakers")).Should().BeFalse();
    }

    [Fact]
    public void ReopenInput_RunningNormally_LeftAloneWithoutReadingTheList()
    {
        DeviceRecoveryRules.ReopenInput("usb-codec", "usb-codec", open: true, stopped: false, Now, Past, NotRead).Should().BeFalse();
    }

    [Fact]
    public void ReopenInput_SoonAfterAFailedTry_WaitsWithoutReadingTheList()
    {
        DeviceRecoveryRules.ReopenInput("usb-codec", "usb-codec", open: false, stopped: true, Now, Later, NotRead).Should().BeFalse();
    }

    [Theory]
    [InlineData(null, "usb-codec")]
    [InlineData("usb-codec", "other")]
    [InlineData("usb-codec", null)]
    public void ReopenInput_NotTheDeviceInUse_LeftToStationSetup(string? saved, string? inUse)
    {
        DeviceRecoveryRules.ReopenInput(saved, inUse, open: false, stopped: true, Now, Past, NotRead).Should().BeFalse();
    }

    [Fact]
    public void ReopenInput_IdsCompareExactly()
    {
        DeviceRecoveryRules.ReopenInput("USB-Codec", "USB-Codec", open: false, stopped: true, Now, Past, Listed("usb-codec")).Should().BeFalse();
    }

    [Fact]
    public void ReopenOutput_FaultedAndListedAgain_Reopens()
    {
        DeviceRecoveryRules.ReopenOutput("usb-codec", "usb-codec", open: true, faulted: true, transmitting: false, Now, Past, Listed("usb-codec"))
            .Should().BeTrue();
    }

    [Fact]
    public void ReopenOutput_WhileTransmitting_WaitsUntilPttIsDown()
    {
        DeviceRecoveryRules.ReopenOutput("usb-codec", "usb-codec", open: true, faulted: true, transmitting: true, Now, Past, NotRead)
            .Should().BeFalse("a fresh output must never start playing into a keyed radio");
        DeviceRecoveryRules.ReopenOutput("usb-codec", "usb-codec", open: false, faulted: false, transmitting: true, Now, Past, NotRead)
            .Should().BeFalse();
    }

    [Fact]
    public void ReopenOutput_PttDownAfterTheOver_Reopens()
    {
        DeviceRecoveryRules.ReopenOutput("usb-codec", "usb-codec", open: true, faulted: true, transmitting: false, Now, Past, Listed("usb-codec"))
            .Should().BeTrue();
    }

    [Fact]
    public void ReopenOutput_WorkingNormally_LeftAlone()
    {
        DeviceRecoveryRules.ReopenOutput("usb-codec", "usb-codec", open: true, faulted: false, transmitting: false, Now, Past, NotRead).Should().BeFalse();
    }

    [Fact]
    public void ReopenOutput_NotListedYet_Waits()
    {
        DeviceRecoveryRules.ReopenOutput("usb-codec", "usb-codec", open: false, faulted: true, transmitting: false, Now, Past, Listed())
            .Should().BeFalse();
    }

    [Fact]
    public void ReopenOutput_SoonAfterAFailedTry_Waits()
    {
        DeviceRecoveryRules.ReopenOutput("usb-codec", "usb-codec", open: false, faulted: true, transmitting: false, Now, Later, NotRead)
            .Should().BeFalse();
    }

    [Theory]
    [InlineData(null, "usb-codec")]
    [InlineData("usb-codec", "other")]
    public void ReopenOutput_NotTheDeviceInUse_LeftToStationSetup(string? saved, string? inUse)
    {
        DeviceRecoveryRules.ReopenOutput(saved, inUse, open: false, faulted: true, transmitting: false, Now, Past, NotRead).Should().BeFalse();
    }
}
