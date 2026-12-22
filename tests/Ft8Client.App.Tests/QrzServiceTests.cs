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
using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;
using Ft8Client.Integrations.Fakes;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

public sealed class QrzServiceTests : IDisposable
{
    private const string LogbookKey = "ABCD-1234-ABCD-1234";
    private readonly string _dir = Directory.CreateTempSubdirectory("costas-qrzservice-").FullName;
    private readonly ManualClock _clock = new(new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc));
    private readonly FakeQrzServer _server;
    private readonly FakeFreeLookupServer _free;
    private readonly AppSettings _settings;
    private readonly InMemorySecretStore _secrets = new();
    private readonly Session _session;
    private readonly CallsignCacheRepository _cache;
    private readonly QsoRepository _qsos;
    private readonly UploadQueueRepository _queue;
    private readonly string _profileId;
    private readonly QrzService _svc;

    private sealed class NoAudio : ISlotSource
    {
        public void BeginSlot(DateTime slotStartUtc, Mode mode)
        {
        }

        public void CancelSlot()
        {
        }

        public SlotAudio? Cutoff(DateTime slotStartUtc, Mode mode) => null;
    }

    private sealed class NoDecoder : IDecoder
    {
        public Task<DecodeResult> DecodeAsync(SlotAudio slot, DecodeContext ctx, CancellationToken ct) => throw new NotSupportedException();
    }

    public QrzServiceTests()
    {
        _server = new FakeQrzServer(LogbookKey, "W7LIT") { Now = () => _clock.UtcNow };
        _server.AddLookup("ZL2RPA", "Bob Smith", "Wellington", null, "New Zealand", "RE78");
        _server.AddLookup("K1ABC", "Ann Jones", "Boston", "MA", "United States", "FN42");
        var freqs = ReferenceData.LoadFrequencies();
        var countries = ReferenceData.LoadCountries();
        var tx = new Transmitter(new SimulatedRig(_clock), new NullAudioOutput { Now = () => _clock.UtcNow }, _clock, freqs);
        _session = new Session(new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40", Band = "20m", Mode = Mode.Ft8 }, new NoDecoder(),
            new NoAudio(), tx, _clock, countries, freqs);
        _free = new FakeFreeLookupServer { Fallback = _server };
        _free.AddUs("K1ABC", "JONES, ANN", "BOSTON, MA 02101", "FN42", "GENERAL");
        _free.AddUs("W1AW", "ARRL HQ OPERATORS CLUB", "NEWINGTON, CT 06111", "FN31pr", "", "CLUB");
        _free.AddHamQth("DL1ABC", "Hans Muster", "Berlin", "Germany", "JO62", 230);
        var s = new AppSettings();
        _settings = s;
        s.Profile.Callsign = "W7LIT";
        var settings = new AppSettingsAccessor(new SettingsStore(Path.Combine(_dir, "settings.json")), s);
        var db = new SqliteDatabase(Path.Combine(_dir, "log.db"));
        _cache = new CallsignCacheRepository(db);
        _qsos = new QsoRepository(db);
        _queue = new UploadQueueRepository(db);
        _profileId = s.Profile.Id;
        _svc = new QrzService(_session, settings, _secrets, _qsos, _queue, new SyncStateRepository(db),
            _cache, countries, _clock, _free)
        {
            Delay = (_, _) => Task.CompletedTask,
        };
        _secrets.Set(SecretNames.QrzUsername, "user");
        _secrets.Set(SecretNames.QrzPassword, "pass");
        _secrets.Set(SecretNames.QrzLogbookKey(_profileId), LogbookKey);
    }

    private void QueueContact(string call)
    {
        var id = _qsos.Insert(new QsoRecord
        {
            ProfileId = _profileId, Call = call, QsoDateOn = _clock.UtcNow, Band = "20m", Mode = "FT8", StationCallsign = "W7LIT",
            RstSent = "-10", RstRcvd = "-12", Source = QsoSource.Local,
        });
        _queue.Enqueue(id, "qrz", _clock.UtcNow);
    }

    public void Dispose()
    {
        _svc.Dispose();
        _free.Dispose();
        _server.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private ServiceStatus QrzStatus => _session.Snapshot.Services[ServiceNames.Qrz];

    private ServiceStatus LookupStatus => _session.Snapshot.Services[ServiceNames.Lookup];

    private void UseFreeLookup()
    {
        _secrets.Delete(SecretNames.QrzUsername);
        _secrets.Delete(SecretNames.QrzPassword);
        _settings.Lookup.Source = null;
    }

    private void SaveHamQth(string user, string secret)
    {
        _secrets.Set(SecretNames.HamQthUsername, user);
        _secrets.Set(SecretNames.HamQthPassword, secret);
    }

    [Fact]
    public async Task LookupOneAsync_WrongPassword_ShowsDownAndStopsLoggingIn()
    {
        _secrets.Set(SecretNames.QrzPassword, "wrong");
        var ct = TestContext.Current.CancellationToken;

        await _svc.LookupOneAsync("ZL2RPA", ct);
        var asked = _server.RequestTimes.Count;
        await _svc.LookupOneAsync("K1ABC", ct);
        _clock.Advance(TimeSpan.FromMinutes(30));
        await _svc.LookupOneAsync("W1AW", ct);

        asked.Should().Be(1);
        _server.RequestTimes.Should().HaveCount(1, "QRZ refused these credentials, so no call logs in again with them");
        LookupStatus.Health.Should().Be(ServiceHealth.Down);
        LookupStatus.Message.Should().Contain("QRZ refused the username or password").And.Contain("paid QRZ XML subscription").And.NotContain("wrong");
        _free.Requests.Where(r => !r.StartsWith("xmldata", StringComparison.Ordinal)).Should().BeEmpty("a refused QRZ login does not fall back to the free lookup");
    }

    [Fact]
    public async Task LookupOneAsync_PasswordChangedAfterRefusal_LooksUpAndRecovers()
    {
        _secrets.Set(SecretNames.QrzPassword, "wrong");
        var ct = TestContext.Current.CancellationToken;
        await _svc.LookupOneAsync("ZL2RPA", ct);

        _secrets.Set(SecretNames.QrzPassword, "pass");
        await _svc.LookupOneAsync("K1ABC", ct);

        _server.XmlLogins.Should().Be(1);
        _cache.GetFresh("K1ABC", _clock.UtcNow)!.Name.Should().Be("Ann Jones");
        LookupStatus.Health.Should().Be(ServiceHealth.Ok);
        LookupStatus.Message.Should().Be("QRZ lookups working");
    }

    [Fact]
    public async Task LookupOneAsync_RefusedLoginPauseOver_TriesAgain()
    {
        _secrets.Set(SecretNames.QrzPassword, "wrong");
        var ct = TestContext.Current.CancellationToken;
        await _svc.LookupOneAsync("ZL2RPA", ct);

        _clock.Advance(QrzService.RefusedLoginPause);
        await _svc.LookupOneAsync("K1ABC", ct);

        _server.RequestTimes.Should().HaveCount(2);
    }

    [Fact]
    public async Task LookupOneAsync_ServerError_ShowsDegradedAndCachesNothing()
    {
        _server.LookupError = "Lookup limit reached";

        await _svc.LookupOneAsync("ZL2RPA", TestContext.Current.CancellationToken);

        LookupStatus.Health.Should().Be(ServiceHealth.Degraded);
        LookupStatus.Message.Should().Contain("Lookup limit reached").And.EndWith("Lookups retrying.");
        _cache.GetFresh("ZL2RPA", _clock.UtcNow).Should().BeNull();
    }

    [Fact]
    public async Task UploadDueAsync_FailedThenUploaded_ReportsOkAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        QueueContact("ZL2RPA");
        _server.FailNext = 1;
        await _svc.UploadDueAsync(ct);
        QrzStatus.Health.Should().Be(ServiceHealth.Degraded);

        _clock.Advance(TimeSpan.FromHours(1));
        await _svc.UploadDueAsync(ct);

        _queue.Count().Should().Be(0);
        QrzStatus.Health.Should().Be(ServiceHealth.Ok, "the upload went through, so the indicator no longer says retrying");
    }

    [Fact]
    public async Task UploadDueAsync_UploadedWhileLookupsRefused_EachLightShowsItsOwnState()
    {
        var ct = TestContext.Current.CancellationToken;
        _secrets.Set(SecretNames.QrzPassword, "wrong");
        await _svc.LookupOneAsync("K1ABC", ct);
        QueueContact("ZL2RPA");

        await _svc.UploadDueAsync(ct);

        _queue.Count().Should().Be(0);
        QrzStatus.Health.Should().Be(ServiceHealth.Ok, "the logbook upload works");
        LookupStatus.Health.Should().Be(ServiceHealth.Down, "an upload working does not hide the refused lookup login");
    }

    [Fact]
    public async Task LookupOneAsync_NothingSetUp_LooksUpUsCallsFreeOnCallook()
    {
        UseFreeLookup();
        _svc.EffectiveSource().Should().Be(CallsignLookupOptions.Free);

        (await _svc.LookupOneAsync("K1ABC", TestContext.Current.CancellationToken)).Should().BeTrue();

        var e = _cache.GetFresh("K1ABC", _clock.UtcNow)!;
        e.Name.Should().Be("Ann Jones");
        e.City.Should().Be("Boston");
        e.State.Should().Be("MA");
        e.Grid.Should().Be("FN42");
        e.LicenseClass.Should().Be("G");
        _session.LookupOf("K1ABC")!.Name.Should().Be("Ann Jones");
        _server.RequestTimes.Should().BeEmpty("no QRZ login is saved");
        _free.LastUserAgent.Should().StartWith("Costas/").And.EndWith("(W7LIT)");
        LookupStatus.Health.Should().Be(ServiceHealth.Ok);
        LookupStatus.Message.Should().Be("Free lookups working (callook.info, US calls)");
    }

    [Fact]
    public async Task LookupOneAsync_FreeWithoutHamQth_NonUsCallNotAskedOrCached()
    {
        UseFreeLookup();

        (await _svc.LookupOneAsync("DL1ABC", TestContext.Current.CancellationToken)).Should().BeFalse();

        _free.Requests.Should().BeEmpty("callook.info only knows US calls and no HamQTH login is saved");
        _cache.GetFresh("DL1ABC", _clock.UtcNow).Should().BeNull("not asked is not a miss");
        _svc.Lookups.IsSettled("DL1ABC").Should().BeTrue("it is not asked about again this run");
    }

    [Fact]
    public async Task LookupOneAsync_FreeWithHamQthLogin_LooksUpEveryCountry()
    {
        UseFreeLookup();
        SaveHamQth("OK1TEST", "secret");
        var ct = TestContext.Current.CancellationToken;

        await _svc.LookupOneAsync("DL1ABC", ct);
        await _svc.LookupOneAsync("K1ABC", ct);

        _cache.GetFresh("DL1ABC", _clock.UtcNow)!.Name.Should().Be("Hans Muster");
        _cache.GetFresh("K1ABC", _clock.UtcNow)!.Name.Should().Be("Ann Jones", "US calls still come from callook.info");
        _free.HamQthLogins.Should().Be(1);
        LookupStatus.Message.Should().Be("Free lookups working (callook.info and HamQTH)");
    }

    [Fact]
    public async Task LookupOneAsync_HamQthApiKey_LooksUpWithoutLogin()
    {
        UseFreeLookup();
        SaveHamQth(string.Empty, _free.HamQthKey);

        await _svc.LookupOneAsync("DL1ABC", TestContext.Current.CancellationToken);

        _cache.GetFresh("DL1ABC", _clock.UtcNow)!.Name.Should().Be("Hans Muster");
        _free.HamQthLogins.Should().Be(0);
    }

    [Fact]
    public async Task LookupOneAsync_HamQthWrongPassword_UsCallsGoOnAndHamQthPaused()
    {
        UseFreeLookup();
        SaveHamQth("OK1TEST", "wrong");
        var ct = TestContext.Current.CancellationToken;

        await _svc.LookupOneAsync("DL1ABC", ct);
        LookupStatus.Health.Should().Be(ServiceHealth.Degraded);
        LookupStatus.Message.Should().Contain("HamQTH refused the callsign or password").And.Contain("outside the US");
        _cache.GetFresh("DL1ABC", _clock.UtcNow).Should().BeNull();
        var asked = _free.Requests.Count;

        await _svc.LookupOneAsync("DL1ABC", ct);
        _free.Requests.Should().HaveCount(asked, "HamQTH refused this login, so it is not tried again for every call");
        await _svc.LookupOneAsync("K1ABC", ct);
        _cache.GetFresh("K1ABC", _clock.UtcNow)!.Name.Should().Be("Ann Jones", "callook.info needs no login");
        _free.Requests.Should().NotContain(r => r.StartsWith("www.hamqth.com", StringComparison.Ordinal) && r.Contains("K1ABC"));
    }

    [Fact]
    public async Task LookupOneAsync_CallookDown_DegradedRetryingAndNothingCached()
    {
        UseFreeLookup();
        _free.CallookStatus = System.Net.HttpStatusCode.ServiceUnavailable;

        await _svc.LookupOneAsync("K1ABC", TestContext.Current.CancellationToken);

        LookupStatus.Health.Should().Be(ServiceHealth.Degraded);
        LookupStatus.Message.Should().Be("callook.info answered HTTP 503. Lookups retrying.");
        _cache.GetFresh("K1ABC", _clock.UtcNow).Should().BeNull();
        _svc.Lookups.IsSettled("K1ABC").Should().BeFalse("it is asked about again later");
    }

    [Fact]
    public async Task LookupOneAsync_CallookUnreachable_HamQthAnswersInstead()
    {
        UseFreeLookup();
        SaveHamQth("OK1TEST", "secret");
        _free.Unreachable.Add("callook.info");
        _free.AddHamQth("K1ABC", "Ann Jones", "Boston", "United States", "FN42", 291, usState: "MA");

        await _svc.LookupOneAsync("K1ABC", TestContext.Current.CancellationToken);

        _cache.GetFresh("K1ABC", _clock.UtcNow)!.Country.Should().Be("United States");
        LookupStatus.Health.Should().Be(ServiceHealth.Ok);
    }

    [Fact]
    public async Task LookupOneAsync_QrzWithoutXmlSubscription_SaysSoAndUsesFreeLookup()
    {
        _server.NonSubscriber = true;
        var ct = TestContext.Current.CancellationToken;

        await _svc.LookupOneAsync("K1ABC", ct);
        LookupStatus.Health.Should().Be(ServiceHealth.Degraded);
        LookupStatus.Message.Should().Contain("no QRZ XML subscription").And.Contain("Using the free lookup instead.");
        var qrzAsks = _server.RequestTimes.Count;

        await _svc.LookupOneAsync("K1ABC", ct);
        await _svc.LookupOneAsync("W1AW", ct);

        _server.RequestTimes.Should().HaveCount(qrzAsks, "QRZ is not asked again while the account has no subscription");
        _cache.GetFresh("K1ABC", _clock.UtcNow)!.Name.Should().Be("Ann Jones");
        _cache.GetFresh("W1AW", _clock.UtcNow)!.Name.Should().Be("ARRL HQ OPERATORS CLUB", "a club's name is kept as the FCC has it");
        LookupStatus.Message.Should().Contain("Using the free lookup instead.");
    }

    [Fact]
    public async Task LookupOneAsync_QrzPickedButNoLogin_SaysSoAndAsksNothing()
    {
        UseFreeLookup();
        _settings.Lookup.Source = CallsignLookupOptions.Qrz;

        (await _svc.LookupOneAsync("K1ABC", TestContext.Current.CancellationToken)).Should().BeFalse();

        _free.Requests.Should().BeEmpty();
        LookupStatus.Health.Should().Be(ServiceHealth.Down);
        LookupStatus.Message.Should().Contain("no QRZ login is saved");
    }

    [Fact]
    public async Task LookupsOff_NothingQueuedOrAsked()
    {
        _settings.Lookup.Source = CallsignLookupOptions.Off;

        _svc.RequestLookup("K1ABC", urgent: true);
        (await _svc.LookupOneAsync("K1ABC", TestContext.Current.CancellationToken)).Should().BeFalse();

        _svc.Lookups.Count.Should().Be(0);
        _free.Requests.Should().BeEmpty();
        LookupStatus.Health.Should().Be(ServiceHealth.Off);
    }

    [Fact]
    public void EffectiveSource_OlderSettingsWithQrzLoginTurnedOff_UsesFreeLookup()
    {
        _settings.Qrz.LookupEnabled = false;
        _svc.EffectiveSource().Should().Be(CallsignLookupOptions.Free);
        _settings.Qrz.LookupEnabled = true;
        _svc.EffectiveSource().Should().Be(CallsignLookupOptions.Qrz, "a station already looking up on QRZ keeps it");
    }

    [Fact]
    public async Task LookupSettingsChanged_HamQthAdded_AsksAgainAboutCallsSkippedOrMissed()
    {
        UseFreeLookup();
        var ct = TestContext.Current.CancellationToken;
        await _svc.LookupOneAsync("DL1ABC", ct);
        await _svc.LookupOneAsync("K9ZZZ", ct);
        _cache.GetFresh("K9ZZZ", _clock.UtcNow)!.Found.Should().BeFalse("callook.info does not know it");
        _svc.RequestLookup("DL1ABC", urgent: true);
        _svc.Lookups.Count.Should().Be(0, "settled for this run");

        SaveHamQth("OK1TEST", "secret");
        _free.AddHamQth("K9ZZZ", "Zed", "Chicago", "United States", "EN61");
        _svc.LookupSettingsChanged();
        _svc.RequestLookup("DL1ABC", urgent: true);
        _svc.Lookups.Count.Should().Be(1);
        await _svc.LookupOneAsync("DL1ABC", ct);
        await _svc.LookupOneAsync("K9ZZZ", ct);

        _cache.GetFresh("DL1ABC", _clock.UtcNow)!.Found.Should().BeTrue();
        _cache.GetFresh("K9ZZZ", _clock.UtcNow)!.Name.Should().Be("Zed", "the remembered miss was forgotten");
        _cache.GetFresh("K1ABC", _clock.UtcNow).Should().BeNull("nothing else was looked up");
    }

    [Fact]
    public async Task TestLookupAsync_AccountWithoutXmlSubscription_SaysItNeedsTheSubscription()
    {
        _server.NonSubscriber = true;

        var (ok, msg) = await _svc.TestLookupAsync("user", "pass", TestContext.Current.CancellationToken);

        ok.Should().BeFalse();
        msg.Should().Contain("no QRZ XML subscription").And.Contain("paid subscription").And.NotContain("refused");
    }

    [Fact]
    public async Task TestLookupAsync_WrongPassword_RemindsOfTheSubscription()
    {
        var (ok, msg) = await _svc.TestLookupAsync("user", "nope", TestContext.Current.CancellationToken);

        ok.Should().BeFalse();
        msg.Should().Be(QrzService.RefusedQrzText());
        msg.Should().Contain("paid QRZ XML subscription");
    }

    [Theory]
    [InlineData("OK1TEST", "secret", true, "HamQTH lookups work.")]
    [InlineData("OK1TEST", "bad", false, "HamQTH refused the callsign or password.")]
    [InlineData("", "hqk_wrong", false, "HamQTH did not accept the API key")]
    public async Task TestHamQthAsync_Login_SaysWhetherItWorks(string user, string secret, bool expectOk, string expected)
    {
        var (ok, msg) = await _svc.TestHamQthAsync(user, secret, TestContext.Current.CancellationToken);

        ok.Should().Be(expectOk);
        msg.Should().StartWith(expected);
    }

    [Fact]
    public async Task TestHamQthAsync_HamQthDown_SaysSo()
    {
        _free.HamQthStatus = System.Net.HttpStatusCode.ServiceUnavailable;

        var (ok, msg) = await _svc.TestHamQthAsync("OK1TEST", "secret", TestContext.Current.CancellationToken);

        ok.Should().BeFalse();
        msg.Should().Be("HamQTH login answered HTTP 503.");
    }

    [Fact]
    public async Task LookupOneAsync_ReplayingRecordings_FreeLookupNeverGoesOut()
    {
        UseFreeLookup();
        var db = new SqliteDatabase(Path.Combine(_dir, "log.db"));
        using var replay = new QrzService(_session, new AppSettingsAccessor(new SettingsStore(Path.Combine(_dir, "s2.json")), _settings), _secrets,
            _qsos, _queue, new SyncStateRepository(db), _cache, ReferenceData.LoadCountries(), _clock, _free, freeLookups: false);

        (await replay.LookupOneAsync("K1ABC", TestContext.Current.CancellationToken)).Should().BeFalse();

        _free.Requests.Should().BeEmpty();
        LookupStatus.Health.Should().Be(ServiceHealth.Off);
    }

    private const string NoSubscriptionReply = "STATUS=AUTH&RESULT=AUTH&REASON=user does not have a valid subscription\n&EXTENDED=";

    private int LogbookRequests => _server.Requests.Count(r => r.ContainsKey("ACTION"));

    [Fact]
    public async Task SyncAsync_KeyForbidden_DownWithQrzReasonAndLikelySubscription()
    {
        _server.Forbidden = NoSubscriptionReply;

        var msg = await _svc.SyncAsync(fromLoop: true, TestContext.Current.CancellationToken);

        QrzStatus.Health.Should().Be(ServiceHealth.Down, "QRZ refused the key; retrying will not help");
        QrzStatus.Message.Should().Contain("user does not have a valid subscription").And.Contain("likely cause").And.Contain("paid subscription")
            .And.NotContain("HTTP 403.");
        msg.Should().Be(QrzStatus.Message);
        _svc.KeyPaused(LogbookKey).Should().BeTrue();
    }

    [Fact]
    public async Task SyncAsync_KeyForbidden_LoopLeavesKeyAloneUntilPauseEnds()
    {
        var ct = TestContext.Current.CancellationToken;
        _server.Forbidden = NoSubscriptionReply;
        await _svc.SyncAsync(fromLoop: true, ct);

        _clock.Advance(TimeSpan.FromMinutes(15));
        await _svc.SyncAsync(fromLoop: true, ct);
        _clock.Advance(QrzService.RefusedKeyPause - TimeSpan.FromMinutes(16));
        await _svc.SyncAsync(fromLoop: true, ct);

        LogbookRequests.Should().Be(1, "the background sync does not ask QRZ again with a key it refused");
        QrzStatus.Health.Should().Be(ServiceHealth.Down, "the indicator keeps saying why while the sync waits");

        _clock.Advance(TimeSpan.FromMinutes(2));
        await _svc.SyncAsync(fromLoop: true, ct);

        LogbookRequests.Should().Be(2, "after the pause the key is tried again, in case the account was upgraded");
        _svc.KeyPaused(LogbookKey).Should().BeTrue("QRZ still refused it, so a new pause starts");
    }

    [Fact]
    public async Task SyncNowAsync_AfterRefusal_OperatorSyncAsksAgainAndRecovers()
    {
        var ct = TestContext.Current.CancellationToken;
        _server.Forbidden = NoSubscriptionReply;
        await _svc.SyncAsync(fromLoop: true, ct);
        _server.Forbidden = null;
        _server.Add("K1ABC", _clock.UtcNow.AddDays(-1));

        var msg = await _svc.SyncNowAsync(ct);

        LogbookRequests.Should().BeGreaterThan(1);
        msg.Should().StartWith("Synced:");
        QrzStatus.Health.Should().Be(ServiceHealth.Ok);
        _svc.KeyPaused(LogbookKey).Should().BeFalse();
        _qsos.Count().Should().Be(1);
    }

    [Fact]
    public async Task SyncAsync_NewKeyAfterRefusal_SyncsAtOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        _server.Forbidden = NoSubscriptionReply;
        await _svc.SyncAsync(fromLoop: true, ct);

        _server.Forbidden = null;
        _server.Key = "NEWK-1234-NEWK-1234";
        _secrets.Set(SecretNames.QrzLogbookKey(_profileId), "NEWK-1234-NEWK-1234");
        await _svc.SyncAsync(fromLoop: true, ct);

        LogbookRequests.Should().BeGreaterThan(1, "the pause belongs to the refused key only");
        QrzStatus.Health.Should().Be(ServiceHealth.Ok);
    }

    [Fact]
    public async Task SyncAsync_BadKeyHttp401_DownWithQrzReasonAndNoSubscriptionHint()
    {
        _server.HttpStatusCodes = true;
        _secrets.Set(SecretNames.QrzLogbookKey(_profileId), "WRONG");

        await _svc.SyncAsync(fromLoop: true, TestContext.Current.CancellationToken);

        QrzStatus.Health.Should().Be(ServiceHealth.Down);
        QrzStatus.Message.Should().Be("invalid api key WRONG");
        _svc.KeyPaused("WRONG").Should().BeTrue();
    }

    [Fact]
    public async Task SyncAsync_ServerUnavailable_DegradedAndNotPaused()
    {
        var ct = TestContext.Current.CancellationToken;
        _server.FailNext = 1;

        await _svc.SyncAsync(fromLoop: true, ct);

        QrzStatus.Health.Should().Be(ServiceHealth.Degraded);
        _svc.KeyPaused(LogbookKey).Should().BeFalse("only a refused key pauses; a passing outage is retried on the next round");
        await _svc.SyncAsync(fromLoop: true, ct);
        QrzStatus.Health.Should().Be(ServiceHealth.Ok);
    }

    [Fact]
    public async Task UploadDueAsync_KeyForbidden_DownAndQueueWaitsUntilRetry()
    {
        var ct = TestContext.Current.CancellationToken;
        QueueContact("ZL2RPA");
        _server.Forbidden = NoSubscriptionReply;

        await _svc.UploadDueAsync(ct);

        QrzStatus.Health.Should().Be(ServiceHealth.Down);
        QrzStatus.Message.Should().Contain("user does not have a valid subscription").And.Contain("paid subscription");
        _queue.Count().Should().Be(1);
        var asked = LogbookRequests;

        _clock.Advance(TimeSpan.FromHours(1));
        await _svc.UploadDueAsync(ct);
        LogbookRequests.Should().Be(asked, "uploads leave a refused key alone");

        _server.Forbidden = null;
        _svc.RetryUploadsNow();
        await _svc.UploadDueAsync(ct);

        _queue.Count().Should().Be(0, "Retry uploads asks QRZ again at once");
        QrzStatus.Health.Should().Be(ServiceHealth.Ok);
        _svc.KeyPaused(LogbookKey).Should().BeFalse();
    }

    [Fact]
    public async Task UploadDueAsync_SyncRefusedKey_UploadsWaitToo()
    {
        var ct = TestContext.Current.CancellationToken;
        _server.Forbidden = NoSubscriptionReply;
        await _svc.SyncAsync(fromLoop: true, ct);
        var asked = LogbookRequests;
        QueueContact("ZL2RPA");

        await _svc.UploadDueAsync(ct);

        LogbookRequests.Should().Be(asked);
        _queue.Count().Should().Be(1);
        QrzStatus.Health.Should().Be(ServiceHealth.Down);
    }

    [Fact]
    public async Task UploadDueAsync_UploadRefusedKey_BackgroundSyncWaitsToo()
    {
        var ct = TestContext.Current.CancellationToken;
        QueueContact("ZL2RPA");
        _server.Forbidden = NoSubscriptionReply;
        await _svc.UploadDueAsync(ct);
        var asked = LogbookRequests;

        await _svc.SyncAsync(fromLoop: true, ct);

        LogbookRequests.Should().Be(asked);
    }

    [Fact]
    public async Task UploadDueAsync_BadKeyHttp401_DownWithoutSubscriptionHint()
    {
        QueueContact("ZL2RPA");
        _server.HttpStatusCodes = true;
        _secrets.Set(SecretNames.QrzLogbookKey(_profileId), "WRONG");

        await _svc.UploadDueAsync(TestContext.Current.CancellationToken);

        QrzStatus.Health.Should().Be(ServiceHealth.Down);
        QrzStatus.Message.Should().Be("invalid api key WRONG");
        _queue.Count().Should().Be(1);
    }

    [Fact]
    public async Task TestKeyAsync_KeyForbidden_SaysQrzReasonAndLikelySubscription()
    {
        _server.Forbidden = NoSubscriptionReply;

        var (ok, msg) = await _svc.TestKeyAsync(LogbookKey, TestContext.Current.CancellationToken);

        ok.Should().BeFalse();
        msg.Should().Contain("user does not have a valid subscription").And.Contain("likely cause").And.Contain("paid subscription");
    }

    [Fact]
    public async Task TestKeyAsync_PassesAfterRefusal_EndsThePause()
    {
        var ct = TestContext.Current.CancellationToken;
        _server.Forbidden = NoSubscriptionReply;
        await _svc.SyncAsync(fromLoop: true, ct);
        _server.Forbidden = null;

        var (ok, _) = await _svc.TestKeyAsync(LogbookKey, ct);

        ok.Should().BeTrue();
        _svc.KeyPaused(LogbookKey).Should().BeFalse();
    }
}
