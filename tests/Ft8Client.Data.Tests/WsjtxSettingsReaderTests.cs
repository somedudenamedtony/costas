// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Wsjtx;

namespace Ft8Client.Data.Tests;

public class WsjtxSettingsReaderTests
{
    private static string Captured => Path.Combine(TestPaths.Samples, "wsjtx", "WSJT-X - TestRig.ini");

    [Fact]
    public void Read_SettingsWrittenByWsjtx_EverySettingCostasUses()
    {
        var configs = WsjtxSettingsReader.Read(Captured);

        var c = configs.Should().ContainSingle().Subject;
        c.Name.Should().Be("Default");
        c.IsCurrent.Should().BeTrue();
        c.Callsign.Should().Be("K1ABC");
        c.Grid.Should().Be("FN42");
        c.Rig.Should().Be("Icom IC-7300");
        c.SerialPort.Should().Be("/dev/ttyS0");
        c.NetworkAddress.Should().BeNull();
        c.Baud.Should().Be(4800);
        c.Ptt.Should().Be("dtr");
        c.PttPort.Should().BeNull("WSJT-X keys the DTR line of the CAT port itself");
        c.HamlibConfig.Should().Be("serial_handshake=Hardware");
        c.AudioIn.Should().Be("costasnull.monitor");
        c.AudioOut.Should().Be("costasnull");
    }

    [Fact]
    public void Read_SeveralConfigurations_CurrentFirstThenOthersByName()
    {
        var ini = QtIniFile.Parse("""
            [Configuration]
            MyCall=k1abc
            Rig=Icom IC-7300
            [MultiSettings]
            CurrentName=Home
            Portable\Configuration\MyCall=K1ABC/P
            Portable\Configuration\Rig=Yaesu FT-818
            Portable\Configuration\PTTMethod=@Variant(\0\0\0\x7f\0\0\0\x1eTransceiverFactory::PTTMethod\0\0\0\0\xfPTT_method_CAT\0)
            Contest%20Rig\Configuration\MyCall=K1ABC
            Contest%20Rig\MultiSettings\Ignored=1
            Empty\General\RxFreq_old=1500
            """);

        var configs = WsjtxSettingsReader.Read(ini);

        configs.Select(c => c.Name).Should().Equal("Home", "Contest Rig", "Portable");
        configs[0].Callsign.Should().Be("K1ABC");
        configs[0].IsCurrent.Should().BeTrue();
        configs[2].Rig.Should().Be("Yaesu FT-818");
        configs[2].Ptt.Should().Be("cat");
        configs[2].IsCurrent.Should().BeFalse();
    }

    [Fact]
    public void Read_NoCurrentName_CalledDefault()
    {
        WsjtxSettingsReader.Read(QtIniFile.Parse("[Configuration]\nMyCall=K1ABC\n")).Single().Name.Should().Be("Default");
    }

    [Fact]
    public void Read_NothingUseful_Empty()
    {
        WsjtxSettingsReader.Read(QtIniFile.Parse("[General]\nRxFreq_old=1500\n[Configuration]\nTxDelay=0.2\n")).Should().BeEmpty();
        WsjtxSettingsReader.Read(QtIniFile.Parse(string.Empty)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"@Variant(\0\0\0\x7f\0\0\0\x1eTransceiverFactory::PTTMethod\0\0\0\0\xfPTT_method_VOX\0)", "vox")]
    [InlineData(@"@Variant(\0\0\0\x7f\0\0\0\x1eTransceiverFactory::PTTMethod\0\0\0\0\xfPTT_method_RTS\0)", "rts")]
    // Qt 6 numbers user types differently; the name inside is what counts.
    [InlineData(@"@Variant(\0\0\x4\0\0\0\0\x1eTransceiverFactory::PTTMethod\0\0\0\0\xfPTT_method_DTR\0)", "dtr")]
    // A length byte that happens to be a letter must not hide the name.
    [InlineData(@"@Variant(\0\0\0\x7f\0\0\0\x1eTransceiverFactory::PTTMethod\0\0\0\0APTT_method_CAT\0)", "cat")]
    [InlineData("1", "cat")]
    [InlineData("3", "rts")]
    [InlineData("4", null)]
    [InlineData("-1", null)]
    [InlineData(@"@Variant(\0\0\0\x7f\0\0\0\x1eTransceiverFactory::PTTMethod\0\0\0\0\xfPTT_method_CATS\0)", null)]
    [InlineData("rubbish", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void PttMethod_StoredValue_CostasName(string? stored, string? expected)
    {
        var value = stored is null ? null : QtIniFile.UnescapeValue(stored);
        WsjtxSettingsReader.PttMethod(value).Should().Be(expected);
    }

    [Fact]
    public void Read_PttPortNamedCat_IsTheCatPort()
    {
        var c = WsjtxSettingsReader.Read(QtIniFile.Parse("[Configuration]\nRig=Icom IC-7300\nCATSerialPort=COM3\nPTTMethod=3\nPTTport=CAT\n")).Single();
        c.Ptt.Should().Be("rts");
        c.PttPort.Should().BeNull();
    }

    [Fact]
    public void Read_SeparatePttPort_Kept()
    {
        var c = WsjtxSettingsReader.Read(QtIniFile.Parse("[Configuration]\nRig=Icom IC-7300\nCATSerialPort=COM3\nPTTMethod=2\nPTTport=COM7\n")).Single();
        c.Ptt.Should().Be("dtr");
        c.PttPort.Should().Be("COM7");
    }

    [Fact]
    public void Read_PttPortWithCatKeying_Ignored()
    {
        var c = WsjtxSettingsReader.Read(QtIniFile.Parse("[Configuration]\nRig=Icom IC-7300\nPTTMethod=1\nPTTport=COM7\n")).Single();
        c.PttPort.Should().BeNull();
    }

    [Theory]
    [InlineData("0", null)]
    [InlineData("abc", null)]
    [InlineData("19200", 19200)]
    public void Read_Baud_NumberOrNull(string stored, int? expected)
    {
        WsjtxSettingsReader.Read(QtIniFile.Parse($"[Configuration]\nRig=Icom IC-7300\nCATSerialRate={stored}\n")).Single().Baud.Should().Be(expected);
    }

    [Fact]
    public void HamlibConfig_EveryOptionAwayFromDefault_AllListed()
    {
        var ini = QtIniFile.Parse("""
            [Configuration]
            CATHandshake=@Variant(\0\0\0\x7f\0\0\0\x1eTransceiverFactory::Handshake\0\0\0\0\x13handshake_XonXoff\0)
            CATDataBits=@Variant(\0\0\0\x7f\0\0\0\x1dTransceiverFactory::DataBits\0\0\0\0\x10seven_data_bits\0)
            CATStopBits=@Variant(\0\0\0\x7f\0\0\0\x1dTransceiverFactory::StopBits\0\0\0\0\xetwo_stop_bits\0)
            CATForceDTR=true
            DTR=true
            CATForceRTS=true
            RTS=false
            """);
        WsjtxSettingsReader.HamlibConfig(ini, "Configuration/")
            .Should().Be("serial_handshake=XONXOFF,data_bits=7,stop_bits=2,dtr_state=ON,rts_state=OFF");
    }

    [Fact]
    public void HamlibConfig_Defaults_Null()
    {
        var ini = QtIniFile.Parse("""
            [Configuration]
            CATHandshake=@Variant(\0\0\0\x7f\0\0\0\x1eTransceiverFactory::Handshake\0\0\0\0\x12handshake_default\0)
            CATDataBits=@Variant(\0\0\0\x7f\0\0\0\x1dTransceiverFactory::DataBits\0\0\0\0\x12\x64\x65\x66\x61ult_data_bits\0)
            CATStopBits=@Variant(\0\0\0\x7f\0\0\0\x1dTransceiverFactory::StopBits\0\0\0\0\x12\x64\x65\x66\x61ult_stop_bits\0)
            CATForceDTR=false
            """);
        WsjtxSettingsReader.HamlibConfig(ini, "Configuration/").Should().BeNull();
    }

    [Fact]
    public void HamlibConfig_NumbersAndNoHandshake_Read()
    {
        var ini = QtIniFile.Parse("[Configuration]\nCATHandshake=1\nCATDataBits=8\nCATStopBits=1\n");
        WsjtxSettingsReader.HamlibConfig(ini, "Configuration/").Should().Be("serial_handshake=None,data_bits=8,stop_bits=1");
    }
}
