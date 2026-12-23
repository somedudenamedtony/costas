// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Net;
using Ft8Client.App.Engine;
using Ft8Client.App.Services;
using Ft8Client.Audio.Backends;
using Ft8Client.Core;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>Wavelog/Cloudlog uploads after the logbook refuses the key or station: one request, then a pause.</summary>
public sealed class CloudlogUploadPauseTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
    private const string WrongKey = """{"status":"failed","reason":"missing or wrong api key"}""";
    private const string Created = """{"status":"created"}""";

    private readonly ManualClock _clock = new(Now);
    private readonly Microsoft.Data.Sqlite.SqliteConnection _keepAlive;
    private readonly SqliteDatabase _db;
    private readonly string _dir = Directory.CreateTempSubdirectory("costas-wavelog-pause").FullName;
    private readonly List<string> _sent = [];
    private (HttpStatusCode Code, string Body) _reply = (HttpStatusCode.Unauthorized, WrongKey);
    private Session? _session;
    private InMemorySecretStore? _secrets;
    private AppSettingsAccessor? _settings;

    public CloudlogUploadPauseTests() => _db = SqliteDatabase.InMemory(out _keepAlive);

    public void Dispose()
    {
        _keepAlive.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public async Task RunOnce_KeyRefused_OneRequestThenPausedWithTheReasonShown()
    {
        await using var service = Service();
        for (var i = 0; i < 5; i++) Queue($"K{i}AAA");

        // The old loop sent each queued contact once, 5 seconds apart, before any of them waited the hour.
        for (var pass = 0; pass < 30; pass++)
        {
            await service.RunOnceAsync(TestContext.Current.CancellationToken);
            _clock.Advance(TimeSpan.FromSeconds(5));
        }

        _sent.Should().HaveCount(1);
        Light().Health.Should().Be(ServiceHealth.Down);
        Light().Message.Should().Contain("missing or wrong api key");
    }

    [Fact]
    public async Task RunOnce_PauseOver_AsksOnceMore()
    {
        await using var service = Service();
        Queue("K1AAA");
        Queue("K2BBB");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _clock.Advance(CloudlogService.RefusedSettingsPause + TimeSpan.FromSeconds(1));
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _sent.Should().HaveCount(2, "one request an hour while the key stays wrong");
    }

    [Fact]
    public async Task RunOnce_KeyChanged_UploadsAtOnce()
    {
        await using var service = Service();
        var id = Queue("K1AAA");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _secrets!.Set(SecretNames.CloudlogKey(_settings!.Current.Profile.Id), "newkey");
        _reply = (HttpStatusCode.Created, Created);
        // The refused contact itself waits its hour; a contact logged since goes at once with the new key.
        var fresh = Queue("K2BBB");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _sent.Should().HaveCount(2);
        new QsoRepository(_db).Get(fresh)!.WavelogUploadState.Should().Be(UploadState.Uploaded);
        new QsoRepository(_db).Get(id)!.WavelogUploadState.Should().Be(UploadState.Queued);
        Light().Health.Should().Be(ServiceHealth.Ok);
    }

    [Fact]
    public async Task UploadNow_WhilePaused_TriesAgainAndSaysTheAnswer()
    {
        await using var service = Service();
        var id = Queue("K1AAA");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _reply = (HttpStatusCode.Created, Created);
        var message = await service.UploadNowAsync(TestContext.Current.CancellationToken);

        message.Should().Be("Uploaded 1 contact to log.example.com.");
        new QsoRepository(_db).Get(id)!.WavelogUploadState.Should().Be(UploadState.Uploaded);

        // Uploads are no longer paused: a new contact goes on the next pass.
        Queue("K2BBB");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        _sent.Should().HaveCount(3);
    }

    [Fact]
    public async Task UploadNow_StillRefused_SaysWhyAndPausesAgain()
    {
        await using var service = Service();
        Queue("K1AAA");
        Queue("K2BBB");

        var message = await service.UploadNowAsync(TestContext.Current.CancellationToken);
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        message.Should().Contain("missing or wrong api key");
        _sent.Should().HaveCount(1, "the background pass does not send the second contact into the same refusal");
    }

    [Fact]
    public async Task RunOnce_SiteDown_NoPause()
    {
        _reply = (HttpStatusCode.BadGateway, "<html>Bad gateway</html>");
        await using var service = Service();
        Queue("K1AAA");
        Queue("K2BBB");

        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromSeconds(5));
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _sent.Should().HaveCount(2, "a passing fault keeps the usual back-off per contact");
        Light().Health.Should().Be(ServiceHealth.Degraded);
    }

    [Fact]
    public async Task RunOnce_ContactRejected_FailsItAndSendsTheRest()
    {
        _reply = (HttpStatusCode.BadRequest, """{"status":"abort","adif_errors":1,"messages":["","Date out of range"]}""");
        await using var service = Service();
        var bad = Queue("K1AAA");

        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        new QsoRepository(_db).Get(bad)!.WavelogUploadState.Should().Be(UploadState.Failed);
        new UploadQueueRepository(_db).All().Should().BeEmpty();
        Light().Health.Should().Be(ServiceHealth.Ok);
        _reply = (HttpStatusCode.Created, Created);
        Queue("K2BBB");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        _sent.Should().HaveCount(2, "a refused contact does not pause the others");
    }

    private ServiceStatus Light() => _session!.Snapshot.Services[ServiceNames.Cloudlog];

    private long Queue(string call)
    {
        var id = new QsoRepository(_db).Insert(new QsoRecord
        {
            ProfileId = _settings!.Current.Profile.Id, StationCallsign = "W7LIT", Call = call, Band = "20m", Mode = "FT8", QsoDateOn = Now.AddMinutes(-30),
        });
        new UploadQueueRepository(_db).Enqueue(id, "cloudlog", _clock.UtcNow.AddSeconds(-1));
        return id;
    }

    private CloudlogService Service()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var s = new AppSettings();
        s.Profile.Callsign = "W7LIT";
        s.Profile.Cloudlog.Url = "https://log.example.com";
        s.Profile.Cloudlog.StationId = "3";
        s.Profile.Cloudlog.UploadOnComplete = true;
        _settings = new AppSettingsAccessor(store, s);
        _secrets = new InMemorySecretStore();
        _secrets.Set(SecretNames.CloudlogKey(s.Profile.Id), "badkey");
        var handler = new Handler(async (request, ct) =>
        {
            var body = await request.Content!.ReadAsStringAsync(ct);
            _sent.Add(body);
            return new HttpResponseMessage(_reply.Code) { Content = new StringContent(_reply.Body) };
        });
        var freqs = ReferenceData.LoadFrequencies();
        var tx = new Transmitter(new SimulatedRig(_clock), new NullAudioOutput { Now = () => _clock.UtcNow }, _clock, freqs);
        _session = new Session(new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40" }, new NoDecoder(), new SilentSource(), tx, _clock,
            ReferenceData.LoadCountries(), freqs);
        return new CloudlogService(_session, _settings, _secrets, new QsoRepository(_db), new UploadQueueRepository(_db), new SyncStateRepository(_db),
            ReferenceData.LoadCountries(), _clock, uploadsAllowed: true, handler);
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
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
