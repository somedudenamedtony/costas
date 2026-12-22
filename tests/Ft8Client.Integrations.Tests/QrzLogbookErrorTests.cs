// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Net;
using System.Text;
using Ft8Client.Core.Geo;
using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;
using Ft8Client.Integrations.Fakes;
using Ft8Client.Integrations.Net;
using Ft8Client.Integrations.Qrz;

namespace Ft8Client.Integrations.Tests;

/// <summary>
/// QRZ's logbook API answers with HTTP error codes as well as its RESULT/REASON body (a bad key gets HTTP 401 since late
/// 2026; a key QRZ will not serve gets 403). The client reads the body instead of throwing it away.
/// </summary>
public sealed class QrzLogbookErrorTests : IDisposable
{
    private const string Key = "ABCD-1234-ABCD-1234";
    private const string NoSubscription = "STATUS=AUTH&RESULT=AUTH&REASON=user does not have a valid subscription\n&EXTENDED=";
    private static readonly CountryFile Countries = ReferenceData.LoadCountries();
    private readonly string _dir = Directory.CreateTempSubdirectory("ft8qrzerr").FullName;
    private readonly ManualClock _clock = new(new DateTime(2026, 12, 22, 3, 0, 0, DateTimeKind.Utc));
    private readonly FakeQrzServer _server;
    private readonly HttpClient _http;

    public QrzLogbookErrorTests()
    {
        _server = new FakeQrzServer(Key, "W7LIT") { Now = () => _clock.UtcNow, HttpStatusCodes = true };
        _http = HttpFactory.Create("W7LIT", _server);
    }

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private QrzLogbookClient Client() => new(_http);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StatusAsync_Http401BadKey_ThrowsAuthWithQrzReason()
    {
        var act = () => Client().StatusAsync("WRONG", Ct);

        var ex = (await act.Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.NeedsSubscription.Should().BeFalse("a 401 is a key QRZ does not know, not a missing subscription");
        ex.Message.Should().Be("invalid api key WRONG");
    }

    [Fact]
    public async Task StatusAsync_Http403WithQrzReason_ThrowsAuthNeedingSubscription()
    {
        _server.Forbidden = NoSubscription;

        var act = () => Client().StatusAsync(Key, Ct);

        var ex = (await act.Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.NeedsSubscription.Should().BeTrue();
        ex.Message.Should().Be("user does not have a valid subscription", "QRZ's own words are kept, not replaced by the HTTP code");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>403 Forbidden</body></html>")]
    [InlineData("RESULT=AUTH&REASON=")]
    public async Task StatusAsync_Http403WithoutReason_SaysTheHttpCode(string body)
    {
        _server.Forbidden = body;

        var act = () => Client().StatusAsync(Key, Ct);

        var ex = (await act.Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.NeedsSubscription.Should().BeTrue();
        ex.Message.Should().Be("QRZ answered HTTP 403");
    }

    [Fact]
    public async Task SyncAsync_FetchForbidden_ThrowsAuthAndStoresNothing()
    {
        _server.Add("K1ABC", _clock.UtcNow.AddDays(-1));
        _server.Forbidden = NoSubscription;
        var db = new SqliteDatabase(Path.Combine(_dir, "log.db"));
        var repo = new QsoRepository(db);
        var sync = new QrzSyncService(Client(), repo, new SyncStateRepository(db), Countries, _clock);

        var act = () => sync.SyncAsync("home", "W7LIT", Key, null, Ct);

        var ex = (await act.Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.NeedsSubscription.Should().BeTrue();
        repo.Count().Should().Be(0);
    }

    [Fact]
    public async Task InsertAsync_Forbidden_AuthFailedNeedingSubscription()
    {
        _server.Forbidden = NoSubscription;

        var r = await Client().InsertAsync(Key, Record(), Ct);

        r.Outcome.Should().Be(QrzInsertOutcome.AuthFailed, "a refused key is not a passing network failure");
        r.NeedsSubscription.Should().BeTrue();
        r.Reason.Should().Be("user does not have a valid subscription");
        _server.Count.Should().Be(0);
    }

    [Fact]
    public async Task InsertAsync_Http401BadKey_AuthFailedWithoutSubscriptionHint()
    {
        var r = await Client().InsertAsync("WRONG", Record(), Ct);

        r.Outcome.Should().Be(QrzInsertOutcome.AuthFailed);
        r.NeedsSubscription.Should().BeFalse();
        r.Reason.Should().Be("invalid api key WRONG");
    }

    [Fact]
    public async Task InsertAsync_ServerUnavailable_StaysTransient()
    {
        _server.FailNext = 1;

        var r = await Client().InsertAsync(Key, Record(), Ct);

        r.Outcome.Should().Be(QrzInsertOutcome.Transient);
        r.Reason.Should().Be("QRZ answered HTTP 503.");
    }

    [Fact]
    public async Task FetchPageAsync_OtherErrorCodeWithQrzAnswer_ReadsTheAnswer()
    {
        using var http = new HttpClient(new Handler(HttpStatusCode.NotFound, "RESULT=FAIL&COUNT=0"));

        var page = await new QrzLogbookClient(http).FetchPageAsync(Key, 0, null, Ct);

        page.Should().BeEmpty("QRZ's empty-page answer is read as one, whatever HTTP code comes with it");
    }

    [Fact]
    public async Task FetchPageAsync_OtherErrorCodeWithQrzFailure_ThrowsQrzReasonNotAuth()
    {
        using var http = new HttpClient(new Handler(HttpStatusCode.BadRequest, "RESULT=FAIL&REASON=invalid option"));

        var act = () => new QrzLogbookClient(http).FetchPageAsync(Key, 0, null, Ct);

        var ex = (await act.Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeFalse();
        ex.Message.Should().Be("invalid option");
    }

    [Fact]
    public async Task StatusAsync_ServerErrorWithoutQrzAnswer_TransientWithCode()
    {
        using var http = new HttpClient(new Handler(HttpStatusCode.BadGateway, "<html>Bad gateway</html>"));

        var act = () => new QrzLogbookClient(http).StatusAsync(Key, Ct);

        var ex = (await act.Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeFalse();
        ex.NeedsSubscription.Should().BeFalse();
        ex.Message.Should().Be("QRZ answered HTTP 502.");
    }

    [Fact]
    public async Task StatusAsync_Http200Auth_StillThrowsAuth()
    {
        _server.HttpStatusCodes = false;

        var act = () => Client().StatusAsync("WRONG", Ct);

        var ex = (await act.Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.NeedsSubscription.Should().BeFalse();
        ex.Message.Should().Be("invalid api key WRONG");
    }

    [Theory]
    [InlineData("API USER:  BOOK:  STATUS: AUTH REASON: invalid api key EXTENDED: ", "invalid api key")]
    [InlineData("invalid api key", "invalid api key")]
    [InlineData("  user does not have a valid subscription  ", "user does not have a valid subscription")]
    [InlineData("STATUS: AUTH REASON: no access", "no access")]
    [InlineData("API USER: BOOK: STATUS: AUTH REASON:  EXTENDED: ", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void CleanReason_Reply_KeepsOnlyQrzReason(string? reason, string? expected) =>
        QrzLogbookClient.CleanReason(reason).Should().Be(expected);

    [Fact]
    public async Task ProcessDueAsync_KeyForbiddenThenAllowed_ReportsAndClearsAuthFailure()
    {
        var db = new SqliteDatabase(Path.Combine(_dir, "log.db"));
        var repo = new QsoRepository(db);
        var queue = new UploadQueueRepository(db);
        var id = repo.Insert(new QsoRecord
        {
            ProfileId = "home", Call = "ZL2RPA", QsoDateOn = _clock.UtcNow, Band = "20m", Mode = "FT8", StationCallsign = "W7LIT",
            RstSent = "-10", RstRcvd = "-12", Source = QsoSource.Local,
        });
        var svc = new QrzUploadService(Client(), repo, queue, _clock, delay: (_, _) => Task.CompletedTask);
        svc.Enqueue(id);
        _server.Forbidden = NoSubscription;

        (await svc.ProcessDueAsync(Key, Ct)).Should().Be(0);

        svc.AuthFailure.Should().NotBeNull();
        svc.AuthFailure!.NeedsSubscription.Should().BeTrue();
        svc.Status.Health.Should().Be(ServiceHealth.Down);
        queue.Count().Should().Be(1, "the contact waits in the queue, it is not dropped");
        repo.Get(id)!.UploadState.Should().Be(UploadState.Queued);

        _server.Forbidden = null;
        _clock.Advance(TimeSpan.FromHours(1));
        (await svc.ProcessDueAsync(Key, Ct)).Should().Be(1);

        svc.AuthFailure.Should().BeNull();
        queue.Count().Should().Be(0);
        repo.Get(id)!.UploadState.Should().Be(UploadState.Uploaded);
    }

    private static Data.Adif.AdifRecord Record() => Data.Adif.AdifMapper.ToAdif(new QsoRecord
    {
        ProfileId = "home", Call = "ZL2RPA", QsoDateOn = new DateTime(2026, 12, 22, 2, 0, 0, DateTimeKind.Utc), Band = "20m", Mode = "FT8",
        StationCallsign = "W7LIT", RstSent = "-10", RstRcvd = "-12", Source = QsoSource.Local,
    });

    private sealed class Handler(HttpStatusCode code, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "text/plain") });
    }
}
