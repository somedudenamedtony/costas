// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using System.Net;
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

namespace Ft8Client.App.Tests;

/// <summary>A first LoTW download too big to come in time goes a year at a time, and carries on where it stopped.</summary>
public sealed class LotwSweepServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Directory.CreateTempSubdirectory("costas-lotw-sweep").FullName;
    private readonly ManualClock _clock = new(Now);
    private readonly SqliteDatabase _db;
    private readonly Microsoft.Data.Sqlite.SqliteConnection _keepAlive;
    private readonly List<Dictionary<string, string>> _asked = [];

    // What LoTW answers: the whole log (no qso_enddate), and one part (by the year of qso_enddate).
    private Func<HttpResponseMessage> _whole = () => Answer(Cut);
    private Func<int, HttpResponseMessage> _part = year => Answer(Report(year));

    public LotwSweepServiceTests() => _db = SqliteDatabase.InMemory(out _keepAlive);

    public void Dispose()
    {
        _keepAlive.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public async Task DownloadNow_WholeLogCutOff_FetchesItAYearAtATime()
    {
        using var service = Service(out var session, out var qsos);
        var changed = 0;
        service.LogChanged += () => changed++;

        var message = await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        _asked.Should().HaveCount(1 + LotwSweep.Count);
        _asked[0].Should().NotContainKey("qso_enddate");
        _asked[1].Should().NotContainKey("qso_startdate");
        _asked[1]["qso_enddate"].Should().Be("2016-12-31");
        _asked[2]["qso_startdate"].Should().Be("2017-01-01");
        _asked[^1]["qso_startdate"].Should().Be("2026-01-01");
        _asked.Skip(1).Should().OnlyContain(q => q["qso_qslsince"] == "1900-01-01", "each part holds every confirmation of its years");
        qsos.List(limit: 100).Should().HaveCount(LotwSweep.Count, "one confirmation in each part");
        message.Should().StartWith($"{LotwSweep.Count} new LoTW confirmations");
        session.Snapshot.Services[ServiceNames.Lotw].Health.Should().Be(ServiceHealth.Ok);
        changed.Should().Be(1);
    }

    [Fact]
    public async Task DownloadNow_AfterTheSweep_UsualDownloadFromADayBeforeItBegan()
    {
        using var service = Service(out _, out _);
        await service.DownloadNowAsync(TestContext.Current.CancellationToken);
        _asked.Clear();
        _whole = () => Answer(Report(2026));

        await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        _asked.Should().ContainSingle();
        _asked[0]["qso_qslsince"].Should().Be(Now.AddDays(-1).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        _asked[0].Should().NotContainKey("qso_enddate");
    }

    [Fact]
    public async Task DownloadNow_PartFails_StopsThereAndCarriesOnNextTime()
    {
        using var service = Service(out var session, out var qsos);
        _part = year => year == 2020 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Answer(Report(year));

        var message = await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        message.Should().Be("LoTW answered 503");
        session.Snapshot.Services[ServiceNames.Lotw].Health.Should().Be(ServiceHealth.Degraded);
        qsos.List(limit: 100).Should().HaveCount(4, "the parts before 2020 are kept");
        var before = _asked.Count;

        _part = year => Answer(Report(year));
        message = await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        _asked[before]["qso_startdate"].Should().Be("2020-01-01", "it carries on with the part that failed, not the whole log");
        _asked.Should().HaveCount(before + 7);
        qsos.List(limit: 100).Should().HaveCount(LotwSweep.Count);
        message.Should().StartWith("7 new LoTW confirmations");
    }

    [Fact]
    public async Task DownloadNow_RestartMidSweep_CarriesOn()
    {
        using (var first = Service(out _, out _))
        {
            _part = year => year == 2018 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Answer(Report(year));
            await first.DownloadNowAsync(TestContext.Current.CancellationToken);
        }
        _asked.Clear();
        _part = year => Answer(Report(year));

        using var second = Service(out _, out var qsos);
        await second.DownloadNowAsync(TestContext.Current.CancellationToken);

        _asked[0]["qso_startdate"].Should().Be("2018-01-01");
        qsos.List(limit: 100).Should().HaveCount(LotwSweep.Count);
    }

    [Fact]
    public async Task DownloadNow_WholeLogComes_NoSweep()
    {
        _whole = () => Answer(Report(2025));
        using var service = Service(out _, out var qsos);

        await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        _asked.Should().ContainSingle();
        qsos.List(limit: 100).Should().ContainSingle();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.OK, "<html><body>Username/password incorrect</body></html>")]
    public async Task DownloadNow_FailsForAnotherReason_NoSweep(HttpStatusCode code, string body)
    {
        _whole = () => new HttpResponseMessage(code) { Content = new StringContent(body) };
        using var service = Service(out _, out _);

        await service.DownloadNowAsync(TestContext.Current.CancellationToken);
        await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        _asked.Should().HaveCount(2).And.OnlyContain(q => !q.ContainsKey("qso_enddate"), "only a report too big to come is split");
    }

    [Fact]
    public async Task DownloadNow_LaterDownloadCutOff_NoSweep()
    {
        _whole = () => Answer(Report(2025));
        using var service = Service(out _, out _);
        await service.DownloadNowAsync(TestContext.Current.CancellationToken);
        _whole = () => Answer(Cut);

        await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        _asked.Should().HaveCount(2, "a download since the last confirmation keeps its place and is tried again whole");
    }

    [Fact]
    public async Task DownloadNow_LoginRefusedMidSweep_RedAndWaitsTheUsualInterval()
    {
        using var service = Service(out var session, out _);
        _part = year => year == 2019 ? Answer("<html><body>Username/password incorrect</body></html>") : Answer(Report(year));

        var message = await service.DownloadNowAsync(TestContext.Current.CancellationToken);

        message.Should().Be("LoTW did not accept the login name or password");
        session.Snapshot.Services[ServiceNames.Lotw].Health.Should().Be(ServiceHealth.Down);
    }

    private const string Cut = """
        <PROGRAMID:4>LoTW
        <APP_LoTW_LASTQSL:19>2026-12-20 18:22:05
        <APP_LoTW_NUMREC:4>5000
        <eoh>
        <CALL:5>JA1AB<BAND:3>20M<MODE:3>FT8<QSO_DATE:8>20261010<TIME_ON:6>201500<QSL_RCVD:1>Y<eor>
        """;

    private static string Report(int year) => $"""
        <PROGRAMID:4>LoTW
        <APP_LoTW_LASTQSL:19>2026-12-20 18:22:05
        <APP_LoTW_NUMREC:1>1
        <eoh>
        <CALL:6>K{year % 10}ABCD<BAND:3>20M<MODE:3>FT8<QSO_DATE:8>{year}0610<TIME_ON:6>201500<QSL_RCVD:1>Y<eor>
        <APP_LoTW_EOF>
        """;

    private static HttpResponseMessage Answer(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private LotwService Service(out Session session, out QsoRepository qsos)
    {
        var s = new AppSettings();
        // Every service in these tests has the same profile id, so a second one sees the first one's saved progress.
        s.Profile.Id = "home";
        s.Profile.Callsign = "W7LIT";
        s.Profile.Lotw.Enabled = true;
        s.Profile.Lotw.Username = "W7LIT";
        var settings = new AppSettingsAccessor(new SettingsStore(Path.Combine(_dir, "settings.json")), s);
        var secrets = new InMemorySecretStore();
        secrets.Set(SecretNames.LotwPassword(s.Profile.Id), "pw");
        var freqs = ReferenceData.LoadFrequencies();
        var tx = new Transmitter(new SimulatedRig(_clock), new NullAudioOutput { Now = () => _clock.UtcNow }, _clock, freqs);
        var countries = ReferenceData.LoadCountries();
        session = new Session(new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40" }, new NoDecoder(), new SilentSource(), tx, _clock, countries, freqs);
        qsos = new QsoRepository(_db);
        var handler = new Handler(request =>
        {
            var query = request.RequestUri!.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
                .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
            _asked.Add(query);
            return query.TryGetValue("qso_enddate", out var end) ? _part(int.Parse(end[..4], CultureInfo.InvariantCulture)) : _whole();
        });
        return new LotwService(session, settings, secrets, qsos, new SyncStateRepository(_db), countries, new AppPaths(Path.Combine(_dir, "home")),
            _clock, NullProcessGuard.Instance, allowed: true, handler);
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
