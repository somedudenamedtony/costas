// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Engine;
using Ft8Client.App.ViewModels;
using Ft8Client.Audio.Backends;
using Ft8Client.Core.Time;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>The app side of naming a radio connection problem: the port check, and the test tone's refusal reason.</summary>
public class RadioProblemWiringTests
{
    private static readonly DateTime Now = new(2026, 1, 4, 2, 53, 59, DateTimeKind.Utc);

    [Theory]
    [InlineData("COM3", true)]
    [InlineData("com3", true)]
    [InlineData("COM9", false)]
    public void SerialPortPresent_WindowsComName_LooksInThePortList(string port, bool expected)
    {
        AppHost.SerialPortPresent(port, windows: true, listed: () => ["COM1", "COM3"], exists: _ => throw new InvalidOperationException("not a path"))
            .Should().Be(expected);
    }

    [Theory]
    [InlineData("/dev/serial/by-id/usb-Silicon_Labs_CP2105-if00", true)]
    [InlineData("/dev/ttyUSB0", false)]
    public void SerialPortPresent_UnixDevicePath_ChecksThePathNotThePortList(string port, bool exists)
    {
        // A by-id link is never in .NET's port list, so only its existence says whether the radio is plugged in.
        AppHost.SerialPortPresent(port, windows: false, listed: () => throw new InvalidOperationException("list not used"), exists: p => p == port && exists)
            .Should().Be(exists);
    }

    [Fact]
    public void SerialPortPresent_RealDeviceFile_Exists()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix device files only.");
        // A character device such as a serial port counts as present (File.Exists is false only for directories and
        // missing paths); a missing one does not.
        AppHost.SerialPortPresent("/dev/null", windows: false).Should().BeTrue();
        AppHost.SerialPortPresent("/dev/ttyCostasNoSuchPort", windows: false).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("127.0.0.1:12345")]
    [InlineData("radio.local:4992")]
    public void SerialPortPresent_NoSerialPort_Unknown(string? port)
    {
        AppHost.SerialPortPresent(port, windows: true, listed: () => ["COM3"], exists: _ => true).Should().BeNull();
    }

    [Fact]
    public void SerialPortPresent_ComNameOnLinux_Unknown()
    {
        // "COM3" saved on Windows and opened on Linux is neither a listed COM port nor a device path.
        AppHost.SerialPortPresent("COM3", windows: false, listed: () => ["COM3"], exists: _ => true).Should().BeNull();
    }

    private static Transmitter Transmitter(out SimulatedRig radio)
    {
        var clock = new ManualClock(Now);
        radio = new SimulatedRig(clock);
        return new Transmitter(radio, new NullAudioOutput { Now = () => clock.UtcNow }, clock, ReferenceData.LoadFrequencies());
    }

    [Fact]
    public async Task TuneNamingRefusal_RadioFault_RadioFaultAndNoPtt()
    {
        var tx = Transmitter(out var radio);

        var (why, refusedBy) = await SetupViewModel.TuneNamingRefusalAsync(tx,
            new TxGuardInput("20m", 14_074_000, 0.1, 2.0, "Costas could not open COM3.", true));

        why.Should().Contain("Costas could not open COM3.");
        refusedBy.Should().Be("radio_fault");
        radio.PttLog.Should().BeEmpty();
    }

    [Fact]
    public async Task TuneNamingRefusal_OutsideTheBand_BandEdge()
    {
        var tx = Transmitter(out var radio);

        var (why, refusedBy) = await SetupViewModel.TuneNamingRefusalAsync(tx, new TxGuardInput("20m", 14_349_000, 0.1, 2.0, null, true));

        why.Should().NotBeNull();
        refusedBy.Should().Be("band_edge");
        radio.PttLog.Should().BeEmpty();
    }

    [Fact]
    public async Task TuneNamingRefusal_NoAudioOutput_NoAudio()
    {
        var tx = Transmitter(out _);

        var (_, refusedBy) = await SetupViewModel.TuneNamingRefusalAsync(tx, new TxGuardInput("20m", 14_074_000, 0.1, 2.0, null, AudioReady: false));

        refusedBy.Should().Be("no_audio");
    }

    [Fact]
    public async Task TuneNamingRefusal_Afterwards_StopsListening()
    {
        var tx = Transmitter(out _);
        var later = new List<string>();
        tx.Refused += later.Add;
        await SetupViewModel.TuneNamingRefusalAsync(tx, new TxGuardInput("20m", 14_074_000, 0.1, 2.0, "down", true));

        tx.DisabledReason = "receive-only preview";
        var (_, refusedBy) = await SetupViewModel.TuneNamingRefusalAsync(tx, new TxGuardInput("20m", 14_074_000, 0.1, 2.0, "down", true));

        refusedBy.Should().Be("disabled", "each test tone reports its own refusal, not one left from an earlier call");
        later.Should().Equal("radio_fault", "disabled");
    }
}
