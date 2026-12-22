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

/// <summary>The eQSL background worker after eQSL refuses the login: it pauses instead of asking every 5 minutes.</summary>
public sealed class EqslServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
    private const string WrongLogin = "<HTML><BODY>Error: No match on eQSL_User/eQSL_Pswd<BR></BODY></HTML>";
    private const string InboxWrongLogin = "<html><body>Download InBox Error: No such Username/Password found</body></html>";
    private const string Added = "<HTML><BODY>Result: 1 out of 1 records added<BR></BODY></HTML>";
    private const string EmptyInbox = "<html><body>You have no log entries</body></html>";

    private readonly ManualClock _clock = new(Now);
    private readonly Microsoft.Data.Sqlite.SqliteConnection _keepAlive;
    private readonly SqliteDatabase _db;
    private readonly string _dir = Directory.CreateTempSubdirectory("costas-eqsl").FullName;
    private readonly List<string> _asked = [];
    private readonly List<(string Service, string Operation, string Result)> _operations = [];
    private string _uploadReply = WrongLogin;
    private string _inboxReply = InboxWrongLogin;
    private Session? _session;
    private InMemorySecretStore? _secrets;
    private AppSettingsAccessor? _settings;

    public EqslServiceTests() => _db = SqliteDatabase.InMemory(out _keepAlive);

    public void Dispose()
    {
        _keepAlive.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public async Task RunOnce_UploadLoginRefused_PausesUploadsAndKeepsTheReasonOnTheLight()
    {
        await using var service = Service(sync: false, upload: true);
        var first = Queue("K2AAA");
        Queue("K3BBB");

        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _asked.Should().Equal("ImportADIF.cfm");
        Light().Health.Should().Be(ServiceHealth.Down);
        Light().Message.Should().Contain("No match on eQSL_User/eQSL_Pswd").And.Contain("Settings");
        _operations.Should().Contain((ServiceNames.Eqsl, "upload", "auth"));
        Qsos().Get(first)!.EqslUploadState.Should().Be(UploadState.Queued);

        // The old loop tried the next contact 5 seconds later, and each one again every 5 minutes.
        for (var i = 0; i < 20; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(5));
            await service.RunOnceAsync(TestContext.Current.CancellationToken);
        }
        _asked.Should().HaveCount(1, "a refused login is left alone");
        Light().Health.Should().Be(ServiceHealth.Down, "the light still says why");
    }

    [Fact]
    public async Task RunOnce_PauseOver_TriesTheLoginAgain()
    {
        await using var service = Service(sync: false, upload: true);
        Queue("K2AAA");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _clock.Advance(EqslService.RefusedLoginPause + TimeSpan.FromSeconds(1));
        _uploadReply = Added;
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _asked.Should().HaveCount(2);
        Light().Health.Should().Be(ServiceHealth.Ok);
        new UploadQueueRepository(_db).All().Should().BeEmpty();
    }

    [Fact]
    public async Task RunOnce_PasswordChangedInSettings_UploadsAtOnce()
    {
        await using var service = Service(sync: false, upload: true);
        var id = Queue("K2AAA");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _secrets!.Set(SecretNames.EqslPassword(_settings!.Current.Profile.Id), "right");
        _uploadReply = Added;
        _clock.Advance(TimeSpan.FromMinutes(10));
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _asked.Should().HaveCount(2, "a new login is not the one eQSL refused");
        Qsos().Get(id)!.EqslUploadState.Should().Be(UploadState.Uploaded);
        service.LoginPaused("W7LIT", "wrong", "").Should().BeTrue("only the old login stays paused");
    }

    [Fact]
    public async Task RunOnce_InboxLoginRefused_PausesSyncAndUploadsTogether()
    {
        await using var service = Service(sync: true, upload: true);
        Queue("K2AAA");

        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        _asked.Should().Equal("DownloadInBox.cfm");
        Light().Health.Should().Be(ServiceHealth.Down);
        Light().Message.Should().Contain("No such Username/Password found");
        _operations.Should().Contain((ServiceNames.Eqsl, "sync", "auth"));

        _clock.Advance(TimeSpan.FromHours(2));
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        _asked.Should().HaveCount(1, "neither the inbox nor the upload asks again during the pause");
    }

    [Fact]
    public async Task SyncNow_AfterARefusal_AsksAnywayAndALoginThatWorksEndsThePause()
    {
        await using var service = Service(sync: true, upload: true);
        Queue("K2AAA");
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        service.LoginPaused("W7LIT", "wrong", "").Should().BeTrue();

        _inboxReply = EmptyInbox;
        var message = await service.SyncNowAsync("W7LIT", "wrong", "", TestContext.Current.CancellationToken);

        message.Should().StartWith("eQSL: 0 inbox cards");
        service.LoginPaused("W7LIT", "wrong", "").Should().BeFalse("the operator's sync worked, so eQSL takes the login again");
        _uploadReply = Added;
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        _asked.Should().Equal("DownloadInBox.cfm", "DownloadInBox.cfm", "ImportADIF.cfm");
    }

    [Fact]
    public async Task SyncNow_StillRefused_SaysWhyAndStaysPaused()
    {
        await using var service = Service(sync: true, upload: false);

        var message = await service.SyncNowAsync("W7LIT", "wrong", "", TestContext.Current.CancellationToken);

        message.Should().Contain("No such Username/Password found").And.Contain("Check the username");
        service.LoginPaused("W7LIT", "wrong", "").Should().BeTrue();
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        _asked.Should().HaveCount(1, "the loop does not repeat the refused sync");
    }

    [Fact]
    public async Task RunOnce_InboxServerTrouble_RetriesInFiveMinutesAsBefore()
    {
        _inboxReply = "<html><body>Error: database maintenance</body></html>";
        await using var service = Service(sync: true, upload: false);

        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        Light().Health.Should().Be(ServiceHealth.Degraded, "not a login problem");
        _operations.Should().Contain((ServiceNames.Eqsl, "sync", "failed"));

        _clock.Advance(TimeSpan.FromMinutes(5));
        await service.RunOnceAsync(TestContext.Current.CancellationToken);
        _asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task RunOnce_UploadServerTrouble_NoPause()
    {
        _uploadReply = "<HTML><BODY>Error: Server busy</BODY></HTML>";
        await using var service = Service(sync: false, upload: true);
        Queue("K2AAA");

        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        Light().Health.Should().Be(ServiceHealth.Degraded);
        service.LoginPaused("W7LIT", "wrong", "").Should().BeFalse();
        _operations.Should().NotContain(o => o.Result == "auth");
    }

    private QsoRepository Qsos() => new(_db);

    private ServiceStatus Light() => _session!.Snapshot.Services[ServiceNames.Eqsl];

    private long Queue(string call)
    {
        var id = Qsos().Insert(new QsoRecord
        {
            ProfileId = _settings!.Current.Profile.Id, StationCallsign = "W7LIT", Call = call, Band = "20m", Mode = "FT8", QsoDateOn = Now.AddMinutes(-30),
        });
        new UploadQueueRepository(_db).Enqueue(id, "eqsl", Now.AddMinutes(-1));
        return id;
    }

    private EqslService Service(bool sync, bool upload)
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var s = new AppSettings();
        s.Profile.Callsign = "W7LIT";
        s.Profile.Eqsl.SyncEnabled = sync;
        s.Profile.Eqsl.UploadOnComplete = upload;
        _settings = new AppSettingsAccessor(store, s);
        _secrets = new InMemorySecretStore();
        _secrets.Set(SecretNames.EqslUsername(s.Profile.Id), "W7LIT");
        _secrets.Set(SecretNames.EqslPassword(s.Profile.Id), "wrong");
        var handler = new Handler(request =>
        {
            var page = request.RequestUri!.Segments[^1];
            _asked.Add(page);
            var body = page == "DownloadInBox.cfm" ? _inboxReply : _uploadReply;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        });
        var freqs = ReferenceData.LoadFrequencies();
        var tx = new Transmitter(new SimulatedRig(_clock), new NullAudioOutput { Now = () => _clock.UtcNow }, _clock, freqs);
        _session = new Session(new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40" }, new NoDecoder(), new SilentSource(), tx, _clock,
            ReferenceData.LoadCountries(), freqs);
        _session.IntegrationOperationFinished += (service, operation, result) => _operations.Add((service, operation, result));
        return new EqslService(_session, _settings, _secrets, Qsos(), new UploadQueueRepository(_db), new EqslInboxRepository(_db),
            new SyncStateRepository(_db), _clock, uploadsAllowed: true, handler);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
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
