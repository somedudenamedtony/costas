// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Engine;
using Ft8Client.App.Services;
using Ft8Client.Audio.Backends;
using Ft8Client.Core;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Processes;
using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;
using Ft8Client.Integrations.Lotw;
using Ft8Client.Rig;
using Ft8Client.Tests.Shared;

namespace Ft8Client.App.Tests;

/// <summary>The LoTW light: download and TQSL upload outcomes together, so a failed upload is not hidden.</summary>
public sealed class LotwLightTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
    private static readonly ServiceStatus Ok = new(ServiceHealth.Ok, "No new LoTW confirmations", Now);
    private static readonly ServiceStatus Amber = new(ServiceHealth.Degraded, "LoTW answered 503", Now);
    private static readonly ServiceStatus Red = new(ServiceHealth.Down, "LoTW did not accept the login name or password", Now);
    private static readonly ServiceStatus UploadOk = new(ServiceHealth.Ok, "Uploaded to LoTW (3 contacts).", Now);
    private static readonly ServiceStatus UploadAmber = new(ServiceHealth.Degraded, "LoTW unreachable.", Now);
    private static readonly ServiceStatus UploadRed = new(ServiceHealth.Down, "TQSL reported an error (check the callsign certificate and Station Location).", Now);

    private readonly string _dir = Directory.CreateTempSubdirectory("costas-lotw-light").FullName;
    private readonly ManualClock _clock = new(Now);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Light_DownloadFineUploadFailed_ShowsTheUpload()
    {
        LotwService.Light(Ok, UploadRed).Should().BeSameAs(UploadRed);
        LotwService.Light(Ok, UploadAmber).Should().BeSameAs(UploadAmber);
    }

    [Fact]
    public void Light_BothFailed_RedBeforeAmber()
    {
        LotwService.Light(Red, UploadAmber).Should().BeSameAs(Red);
        LotwService.Light(Amber, UploadRed).Should().BeSameAs(UploadRed);
        LotwService.Light(Amber, UploadAmber).Should().BeSameAs(Amber, "on a tie the download's news shows");
    }

    [Fact]
    public void Light_DownloadFailedUploadFine_ShowsTheDownload()
    {
        LotwService.Light(Red, UploadOk).Should().BeSameAs(Red);
        LotwService.Light(Amber, UploadOk).Should().BeSameAs(Amber);
    }

    [Fact]
    public void Light_AllFine_DownloadNewsFirst() => LotwService.Light(Ok, UploadOk).Should().BeSameAs(Ok);

    [Fact]
    public void Light_DownloadsOff_ShowsTheUploadOrOff()
    {
        LotwService.Light(null, UploadOk).Should().BeSameAs(UploadOk);
        LotwService.Light(null, UploadRed).Should().BeSameAs(UploadRed);
        LotwService.Light(null, null).Health.Should().Be(ServiceHealth.Off, "nothing set up: no light");
    }

    [Theory]
    [InlineData(0, ServiceHealth.Ok)]
    [InlineData(8, ServiceHealth.Ok)]
    [InlineData(9, ServiceHealth.Ok)]
    [InlineData(4, ServiceHealth.Down)]
    [InlineData(5, ServiceHealth.Down)]
    [InlineData(6, ServiceHealth.Down)]
    [InlineData(7, ServiceHealth.Down)]
    [InlineData(10, ServiceHealth.Down)]
    [InlineData(1, ServiceHealth.Degraded)]
    [InlineData(2, ServiceHealth.Degraded)]
    [InlineData(3, ServiceHealth.Degraded)]
    [InlineData(11, ServiceHealth.Degraded)]
    [InlineData(42, ServiceHealth.Degraded)]
    public void UploadHealth_TqslExitCode_RedOnlyWhenTheOperatorMustFixSomething(int code, ServiceHealth health) =>
        LotwService.UploadHealth(new TqslResult(code, TqslResult.Describe(code))).Should().Be(health);

    [Theory]
    [InlineData("Could not start TQSL: access denied", ServiceHealth.Down)]
    [InlineData("TQSL took too long and was stopped", ServiceHealth.Degraded)]
    [InlineData("TQSL was stopped", ServiceHealth.Degraded)]
    public void UploadHealth_TqslDidNotRun_RedOnlyWhenItCannotStart(string message, ServiceHealth health) =>
        LotwService.UploadHealth(new TqslResult(-1, message)).Should().Be(health);

    [Theory]
    [InlineData("LoTW did not accept the login name or password", true)]
    [InlineData("LoTW answered 503", false)]
    [InlineData("LoTW did not answer in 15 minutes", false)]
    [InlineData("LoTW sent something other than a report", false)]
    public void LoginRefused_DownloadError_OnlyForTheLogin(string error, bool refused) =>
        LotwService.LoginRefused(error).Should().Be(refused);

    [Fact]
    public async Task UploadNow_TqslMissing_LightRedEvenWithDownloadsOff()
    {
        using var host = Host(tqslPath: Path.Combine(_dir, "no-such-tqsl"));

        var message = await host.Service.UploadNowAsync(TestContext.Current.CancellationToken);

        message.Should().StartWith("TQSL not found");
        host.Light().Health.Should().Be(ServiceHealth.Down);
        host.Light().Message.Should().StartWith("TQSL not found");
    }

    [Fact]
    public async Task UploadNow_TqslCertificateError_LightRedThenGreenAfterAGoodRun()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in TQSL is a shell script.");
        var tqsl = Path.Combine(_dir, "tqsl");
        ExecutableScript.Write(tqsl, "#!/bin/sh\necho 'Error: no certificate for W7LIT' >&2\nexit 4\n");
        using var host = Host(tqsl);
        var id = host.Contact();

        var message = await host.Service.UploadNowAsync(TestContext.Current.CancellationToken);

        message.Should().Contain("TQSL reported an error").And.Contain("no certificate for W7LIT");
        host.Light().Health.Should().Be(ServiceHealth.Down);
        host.Light().Message.Should().Be(message);
        host.Qsos.Get(id)!.LotwUploadState.Should().NotBe(UploadState.Uploaded);

        File.Delete(tqsl);
        ExecutableScript.Write(tqsl, "#!/bin/sh\nexit 0\n");
        message = await host.Service.UploadNowAsync(TestContext.Current.CancellationToken);

        message.Should().Be("Uploaded to LoTW (1 contacts).");
        host.Light().Health.Should().Be(ServiceHealth.Ok);
        host.Qsos.Get(id)!.LotwUploadState.Should().Be(UploadState.Uploaded);
    }

    [Fact]
    public async Task UploadNow_LotwUnreachable_LightAmber()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in TQSL is a shell script.");
        var tqsl = Path.Combine(_dir, "tqsl");
        ExecutableScript.Write(tqsl, "#!/bin/sh\nexit 11\n");
        using var host = Host(tqsl);
        host.Contact();

        await host.Service.UploadNowAsync(TestContext.Current.CancellationToken);

        host.Light().Health.Should().Be(ServiceHealth.Degraded);
        host.Light().Message.Should().Be("LoTW unreachable.");
    }

    [Fact]
    public async Task UploadNow_NothingWaitingAfterAFailure_ClearsTheUploadProblem()
    {
        using var host = Host(tqslPath: Path.Combine(_dir, "no-such-tqsl"));
        await host.Service.UploadNowAsync(TestContext.Current.CancellationToken);
        host.Light().Health.Should().Be(ServiceHealth.Down);

        // TQSL installed now and every contact already on LoTW: the old problem no longer applies.
        var tqsl = Path.Combine(_dir, "tqsl");
        ExecutableScript.Write(tqsl, OperatingSystem.IsWindows() ? "" : "#!/bin/sh\nexit 0\n");
        host.Settings.Update(s => s.Lotw.TqslPath = tqsl);
        var message = await host.Service.UploadNowAsync(TestContext.Current.CancellationToken);

        message.Should().Be("Every contact is already on LoTW.");
        host.Light().Health.Should().Be(ServiceHealth.Off, "downloads are off and nothing is wrong");
    }

    private TestHost Host(string tqslPath)
    {
        var db = SqliteDatabase.InMemory(out var keepAlive);
        var s = new AppSettings();
        s.Profile.Callsign = "W7LIT";
        s.Profile.Lotw.UploadOnComplete = true;
        s.Lotw.TqslPath = tqslPath;
        var settings = new AppSettingsAccessor(new SettingsStore(Path.Combine(_dir, "settings.json")), s);
        var freqs = ReferenceData.LoadFrequencies();
        var tx = new Transmitter(new SimulatedRig(_clock), new NullAudioOutput { Now = () => _clock.UtcNow }, _clock, freqs);
        var countries = ReferenceData.LoadCountries();
        var session = new Session(new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40" }, new NoDecoder(), new SilentSource(), tx, _clock, countries, freqs);
        var qsos = new QsoRepository(db);
        var service = new LotwService(session, settings, new InMemorySecretStore(), qsos, new SyncStateRepository(db), countries,
            new AppPaths(Path.Combine(_dir, "home")), _clock, NullProcessGuard.Instance, allowed: true);
        return new TestHost(service, session, settings, qsos, keepAlive);
    }

    private sealed record TestHost(LotwService Service, Session Session, AppSettingsAccessor Settings, QsoRepository Qsos,
        Microsoft.Data.Sqlite.SqliteConnection KeepAlive) : IDisposable
    {
        public ServiceStatus Light() => Session.Snapshot.Services[ServiceNames.Lotw];

        public long Contact() => Qsos.Insert(new QsoRecord
        {
            ProfileId = Settings.Current.Profile.Id, StationCallsign = "W7LIT", Call = "K1ABC", Band = "20m", Mode = "FT8",
            QsoDateOn = Now.AddHours(-1), Source = QsoSource.Local,
        });

        public void Dispose()
        {
            Service.Dispose();
            KeepAlive.Dispose();
        }
    }

    private sealed class NoDecoder : IDecoder
    {
        public Task<DecodeResult> DecodeAsync(SlotAudio slot, DecodeContext ctx, CancellationToken ct) =>
            Task.FromResult(new DecodeResult([], TimeSpan.Zero, DecodeStatus.Ok));
    }

    private sealed class SilentSource : ISlotSource
    {
        public void BeginSlot(DateTime slotStartUtc, Mode mode)
        {
        }

        public void CancelSlot()
        {
        }

        public SlotAudio? Cutoff(DateTime slotStartUtc, Mode mode) => null;
    }
}
