// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.ViewModels;
using Ft8Client.Data.Database;
using Ft8Client.Data.Wsjtx;
using Ft8Client.Rig;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

public class SetupWsjtxTests
{
    private static readonly HamlibModel[] Models =
    [
        new(2, "Hamlib", "NET rigctl", "Stable"),
        new(3073, "Icom", "IC-7300", "Stable"),
        new(1049, "Yaesu", "FT-991", "Stable"),
        HamlibModel.DxLabCommander,
    ];

    private static WsjtxConfiguration Config(string? rig = "Icom IC-7300") => new()
    {
        Name = "Default",
        Callsign = "K1ABC",
        Grid = "FN42",
        Rig = rig,
        SerialPort = "COM9",
        Baud = 19200,
        Ptt = "dtr",
        HamlibConfig = "serial_handshake=Hardware",
        AudioIn = "No audio (simulation)",
        AudioOut = "Speakers (Nowhere)",
    };

    [Fact]
    public async Task ApplyWsjtx_SerialRadio_FillsStationRadioAndSound()
    {
        await WithSetup(vm =>
        {
            vm.HamlibConfig = "civaddr=0x94,serial_handshake=None";

            var note = vm.ApplyWsjtx(Config());

            vm.Callsign.Should().Be("K1ABC");
            vm.Grid.Should().Be("FN42");
            vm.AudioOnly.Should().BeFalse();
            vm.Manufacturer.Should().Be("Icom");
            vm.Model!.Number.Should().Be(3073);
            vm.Port.Should().Be("COM9");
            vm.Ports.Should().Contain("COM9");
            vm.Baud.Should().Be("19200");
            vm.Ptt.Should().Be("dtr");
            vm.PttPort.Should().BeEmpty();
            vm.HamlibConfig.Should().Be("civaddr=0x94,serial_handshake=None", "the operator's own value is kept");
            vm.Input!.Name.Should().Be("No audio (simulation)");
            note.Should().Be("Copied from WSJT-X: callsign, grid, radio (Icom IC-7300 on COM9), sound card. Check each step before you go on. "
                             + "Not found on this computer, so choose it on the Audio step: Speakers (Nowhere).");
        });
    }

    [Fact]
    public async Task ApplyWsjtx_SeparatePttPortAndNewHamlibSetting_Added()
    {
        await WithSetup(vm =>
        {
            vm.ApplyWsjtx(Config() with { PttPort = "COM12", Ptt = "rts" });

            vm.Ptt.Should().Be("rts");
            vm.PttPort.Should().Be("COM12");
            vm.PttPortChoices.Should().Contain("COM12");
            vm.HamlibConfig.Should().Contain("serial_handshake=Hardware");
        });
    }

    [Fact]
    public async Task ApplyWsjtx_NetworkModel_TakesAddress()
    {
        await WithSetup(vm =>
        {
            var note = vm.ApplyWsjtx(Config("Hamlib NET rigctl") with { NetworkAddress = "192.168.1.5:4532", Ptt = "cat" });

            vm.Model!.Number.Should().Be(2);
            vm.NetworkAddress.Should().Be("192.168.1.5:4532");
            vm.Ptt.Should().Be("cat");
            note.Should().Contain("radio (Hamlib NET rigctl on 192.168.1.5:4532)");
        });
    }

    [Fact]
    public async Task ApplyWsjtx_Commander_PicksCostasCommanderEntry()
    {
        await WithSetup(vm =>
        {
            vm.ApplyWsjtx(Config("DX Lab Suite Commander") with { NetworkAddress = "127.0.0.1:52002", Ptt = "cat" });

            HamlibModel.IsDxLabCommander(vm.Model!.Number).Should().BeTrue();
            vm.NetworkAddress.Should().Be("127.0.0.1:52002");
        });
    }

    [Theory]
    [InlineData("Ham Radio Deluxe")]
    [InlineData("OmniRig Rig 1")]
    [InlineData("Elecraft K3")]
    public async Task ApplyWsjtx_RadioCostasCannotUse_SaysSoAndLeavesRadio(string rig)
    {
        await WithSetup(vm =>
        {
            var note = vm.ApplyWsjtx(Config(rig));

            vm.Model.Should().BeNull();
            vm.Callsign.Should().Be("K1ABC");
            note.Should().Contain($"Costas cannot use WSJT-X's radio choice {rig}");
        });
    }

    [Fact]
    public async Task ApplyWsjtx_NoCatKeyedByVox_AudioOnly()
    {
        await WithSetup(vm =>
        {
            var note = vm.ApplyWsjtx(Config("None") with { Ptt = "vox" });

            vm.AudioOnly.Should().BeTrue();
            vm.Ptt.Should().Be("vox");
            note.Should().Contain("no CAT control, keyed by VOX");
        });
    }

    [Fact]
    public async Task ApplyWsjtx_NoCatKeyedByLine_SaysCostasCannot()
    {
        await WithSetup(vm =>
        {
            var note = vm.ApplyWsjtx(Config("None") with { Ptt = "rts" });

            vm.AudioOnly.Should().BeFalse();
            note.Should().Contain("keys this radio with the RTS line and no CAT control");
        });
    }

    [Fact]
    public async Task ApplyWsjtx_BaudCostasDoesNotOffer_LeftAutomaticWithNote()
    {
        await WithSetup(vm =>
        {
            var note = vm.ApplyWsjtx(Config() with { Baud = 1200 });

            vm.BaudChoice.Should().Be("Automatic");
            note.Should().Contain("1200 baud");
        });
    }

    [Fact]
    public async Task ApplyWsjtx_RadioListNotLoaded_SaysWhy()
    {
        await WithSetup(vm =>
        {
            vm.UseModelsForTests([]);

            var note = vm.ApplyWsjtx(Config());

            vm.Model.Should().BeNull();
            note.Should().Contain("the radio list could not be loaded");
        }, models: false);
    }

    [Fact]
    public async Task ApplyWsjtx_Empty_NothingCopied()
    {
        await WithSetup(vm =>
        {
            vm.ApplyWsjtx(new WsjtxConfiguration { Name = "X" }).Should().Be("Nothing could be copied from this WSJT-X configuration.");
        });
    }

    [Fact]
    public async Task Setup_WsjtxSettingsOnThisComputer_Offered()
    {
        await WithSetup(vm =>
        {
            vm.HasWsjtxChoices.Should().BeTrue();
            var choice = vm.WsjtxChoices.Should().ContainSingle().Subject;
            choice.Label.Should().Be("WSJT-X - TestRig, configuration Default: K1ABC, Icom IC-7300");

            vm.CopyFromWsjtxCommand.Execute(choice);

            vm.Callsign.Should().Be("K1ABC");
            vm.WsjtxNote.Should().StartWith("Copied from WSJT-X:");
        }, wsjtx: true);
    }

    [Fact]
    public async Task Setup_NoWsjtx_CardHidden()
    {
        await WithSetup(vm => vm.HasWsjtxChoices.Should().BeFalse());
    }

    [Fact]
    public async Task Setup_SettingsFileWithNothingUseful_NotOffered()
    {
        await WithSetup(vm => vm.HasWsjtxChoices.Should().BeFalse(), wsjtx: true, junk: true);
    }

    [Theory]
    [InlineData("", "a=1,b=2", "a=1,b=2")]
    [InlineData(null, "a=1", "a=1")]
    [InlineData("a=9", "a=1,b=2", "a=9,b=2")]
    [InlineData(" A = 9 , c=3", "a=1", "A = 9,c=3")]
    public void MergeHamlibConfig_KeepsOperatorValues(string? current, string extra, string expected) =>
        SetupViewModel.MergeHamlibConfig(current, extra).Should().Be(expected);

    private static async Task WithSetup(Action<SetupViewModel> test, bool models = true, bool wsjtx = false, bool junk = false)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-setupwsjtx-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        SqliteDatabase? database = null;
        try
        {
            if (wsjtx)
            {
                var settings = Path.Combine(dir, "wsjtx-settings");
                Directory.CreateDirectory(settings);
                var ini = Path.Combine(settings, "WSJT-X - TestRig.ini");
                File.Copy(Path.Combine(TestPaths.Samples, "wsjtx", "WSJT-X - TestRig.ini"), ini);
                if (junk) File.WriteAllBytes(ini, [0xFF, 0x00, 0x5B, 0x0A, 0x3D, 0x3D, 0xFE]);
            }
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var vm = new SetupViewModel(host);
            if (models) vm.UseModelsForTests(Models);
            test(vm);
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
