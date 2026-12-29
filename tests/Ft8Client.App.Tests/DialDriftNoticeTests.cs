// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Headless;
using Ft8Client.App.ViewModels;
using Ft8Client.Core;
using Ft8Client.Core.Bands;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Decoding;
using Ft8Client.Data.Database;
using Ft8Client.Data.Settings;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

/// <summary>
/// The notice beside the dial when the radio settles off the band's usual frequency (owner request 2026-12-29): when it
/// shows, when it stays quiet, and that only its Go to button retunes the radio.
/// </summary>
public class DialDriftNoticeTests
{
    private const long Usual = 14_074_000;
    private const long Drifted = 14_073_986;

    private static async Task WithViewModelAsync(Func<MainViewModel, AppHost, Task> test)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-drift-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        var settings = new AppSettings { SetupComplete = true };
        settings.Updates.CheckEnabled = false;
        settings.PskReporter.FeedEnabled = false;
        settings.Usage.Enabled = false;
        settings.Dxpeditions.Enabled = false;
        new SettingsStore(Path.Combine(dir, "settings.json")).Save(settings);
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DialDriftNoticeTests).Assembly);
            await session.DispatchThenStop(host, async () =>
            {
                // No waiting for the dial to settle: the settle time itself is covered by DialDriftWatchTests.
                var vm = new MainViewModel(host) { DriftWatch = new DialDriftWatch(TimeSpan.Zero) };
                await test(vm, host);
            }, CancellationToken.None);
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

    private static Engine.SessionSnapshot At(AppHost host, long dialHz, Mode mode = Mode.Ft8) =>
        host.Session.Snapshot with { Band = "20m", Mode = mode, DialHz = dialHz, Transmitting = false, Quiet = null, Contact = null };

    private static long RadioDial(AppHost host) => host.Rig.GetStateAsync(CancellationToken.None).GetAwaiter().GetResult().FrequencyHz;

    [Fact]
    public async Task Apply_DialDrifted_ShowsHowFarAndGoTo() => await WithViewModelAsync((vm, host) =>
    {
        vm.Apply(At(host, Drifted));
        vm.DriftVisible.Should().BeTrue();
        vm.DriftText.Should().Be("Dial 14 Hz low");
        vm.DriftShortText.Should().Be("\u221214 Hz");
        vm.DriftGoText.Should().Be("Go to 14.074");
        vm.DriftExplain.Should().Contain("FT8").And.Contain("20 m").And.Contain("14.074");
        vm.DriftTip.Should().StartWith("Dial 14 Hz low. ").And.EndWith(vm.DriftExplain);
        vm.DriftLongVisible.Should().BeTrue();
        vm.DriftFoldedVisible.Should().BeFalse();
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Apply_OnTheUsualDial_Hidden() => await WithViewModelAsync((vm, host) =>
    {
        vm.Apply(At(host, Drifted));
        vm.Apply(At(host, Usual));
        vm.DriftVisible.Should().BeFalse();
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Apply_NoticeShown_RadioNotRetuned() => await WithViewModelAsync((vm, host) =>
    {
        var before = RadioDial(host);
        vm.Apply(At(host, Drifted));
        vm.Tick();
        RadioDial(host).Should().Be(before, "the radio is the source of truth; only the operator's click on Go to tunes it");
        return Task.CompletedTask;
    });

    [Fact]
    public async Task DriftGo_Clicked_TunesTheRadioToTheUsualDialAndHides() => await WithViewModelAsync(async (vm, host) =>
    {
        vm.Apply(At(host, Drifted));
        vm.DriftVisible.Should().BeTrue();

        await vm.DriftGoCommand.ExecuteAsync(null);

        RadioDial(host).Should().Be(Usual);
        host.Session.Snapshot.DialHz.Should().Be(Usual);
        vm.DriftVisible.Should().BeFalse();
    });

    [Fact]
    public async Task DriftGo_WhileTransmitting_DoesNothing() => await WithViewModelAsync(async (vm, host) =>
    {
        var before = RadioDial(host);
        vm.Apply(At(host, Drifted) with { Transmitting = true });
        vm.DriftVisible.Should().BeTrue("the dial is still off during a transmission");
        vm.CanChangeBand.Should().BeFalse("the button is disabled under a transmission");
        await vm.DriftGoCommand.ExecuteAsync(null);
        RadioDial(host).Should().Be(before, "the radio never changes frequency under a transmission");
    });

    [Fact]
    public async Task Apply_DialChosenInCostas_Hidden() => await WithViewModelAsync(async (vm, host) =>
    {
        (await host.TuneDialAsync(14_090_000)).Should().BeNull();
        host.ChosenDialHz.Should().Be(14_090_000);
        vm.Apply(At(host, 14_090_000));
        vm.DriftVisible.Should().BeFalse("a frequency typed or saved in Costas (a DXpedition's, say) is on purpose");
    });

    [Fact]
    public async Task SetBand_AfterAChosenDial_ForgetsIt() => await WithViewModelAsync(async (vm, host) =>
    {
        await host.TuneDialAsync(14_090_000);
        await host.SetBandAsync("20m", Mode.Ft8);
        host.ChosenDialHz.Should().BeNull();
        vm.Apply(At(host, 14_090_000));
        vm.DriftVisible.Should().BeTrue();
    });

    [Fact]
    public async Task DriftDismiss_SameDial_StaysHiddenUntilTheDialMoves() => await WithViewModelAsync((vm, host) =>
    {
        vm.Apply(At(host, Drifted));
        vm.DriftDismissCommand.Execute(null);
        vm.DriftVisible.Should().BeFalse();
        vm.Apply(At(host, Drifted));
        vm.Tick();
        vm.DriftVisible.Should().BeFalse();
        vm.Apply(At(host, Drifted - 20));
        vm.DriftVisible.Should().BeTrue();
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Apply_HoundContact_Hidden() => await WithViewModelAsync((vm, host) =>
    {
        var hound = new ContactView("C5R", "IK13", ContactFlow.Hound, ContactOutcome.InProgress, null, null, [], false, false, string.Empty);
        vm.Apply(At(host, 14_090_000) with { Contact = hound });
        vm.DriftVisible.Should().BeFalse("a Hound sits on the Fox's frequency on purpose");
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Apply_QuietReadoutSaysDialOff_OnlyOneNotice() => await WithViewModelAsync((vm, host) =>
    {
        var quiet = new QuietReadout(QuietCause.DialOff, "No decodes: the dial is on 14.090, not the usual FT8 frequency for 20 m.", Usual);
        var snapshot = At(host, 14_090_000) with { Quiet = quiet };
        vm.Apply(snapshot);
        vm.QuietVisible.Should().BeTrue();
        vm.DriftVisible.Should().BeFalse("the quiet line already says it, with its own Go to");
        vm.Tab = 1; // the quiet line is on Operate only, so elsewhere the notice is the one that says it
        vm.Apply(snapshot);
        vm.DriftVisible.Should().BeTrue();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(Mode.Rtty, 14_081_000)]
    [InlineData(Mode.Psk31, 14_070_500)]
    public async Task Apply_KeyboardMode_Hidden(Mode mode, long dial) => await WithViewModelAsync((vm, host) =>
    {
        vm.Apply(At(host, dial, mode));
        vm.DriftVisible.Should().BeFalse();
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Apply_OutsideTheBand_OffBandWarningInstead() => await WithViewModelAsync((vm, host) =>
    {
        vm.Apply(At(host, 14_400_000));
        vm.DriftVisible.Should().BeFalse("the status line's outside-the-bands warning covers it");
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Apply_NoDial_Hidden() => await WithViewModelAsync((vm, host) =>
    {
        vm.Apply(At(host, 0));
        vm.DriftVisible.Should().BeFalse();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(14_073_986, "Dial 14 Hz low", "\u221214 Hz")]
    [InlineData(14_074_010, "Dial 10 Hz high", "+10 Hz")]
    [InlineData(14_074_999, "Dial 999 Hz high", "+999 Hz")]
    [InlineData(14_075_000, "Dial 1 kHz high", "+1 kHz")]
    [InlineData(14_071_500, "Dial 2.5 kHz low", "\u22122.5 kHz")]
    [InlineData(14_090_000, "Dial 16 kHz high", "+16 kHz")]
    public void DriftDescription_Offsets_ReadsInHzOrKHz(long dial, string expected, string expectedShort)
    {
        var drift = new DialDrift(new FrequencyEntry("20m", Mode.Ft8, Usual, 14_000_000, 14_350_000), dial);
        MainViewModel.DriftDescription(drift).Should().Be(expected);
        MainViewModel.DriftShort(drift).Should().Be(expectedShort);
    }

    [Fact]
    public async Task DriftFolded_Set_SwapsTheWholeNoticeForTheButton() => await WithViewModelAsync((vm, host) =>
    {
        vm.Apply(At(host, Drifted));
        vm.DriftFolded = true;
        vm.DriftLongVisible.Should().BeFalse();
        vm.DriftFoldedVisible.Should().BeTrue();
        vm.Apply(At(host, Usual));
        vm.DriftFoldedVisible.Should().BeFalse("folded or not, nothing shows on the usual dial");
        return Task.CompletedTask;
    });
}
