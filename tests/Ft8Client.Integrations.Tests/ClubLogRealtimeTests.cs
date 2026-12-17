// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Ft8Client.Core.Time;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Integrations.ClubLog;
using Ft8Client.Integrations.Net;

namespace Ft8Client.Integrations.Tests;

public class ClubLogRealtimeTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 2, 0, 0, DateTimeKind.Utc);
    private const string Created = """{"status":"created","qsoid":123,"message":"QSO created"}""";
    private const string Unauthorized = """{"error":{"code":"unauthorized","message":"Invalid token"}}""";

    private sealed class Rig : IDisposable
    {
        private readonly Microsoft.Data.Sqlite.SqliteConnection _keepAlive;
        private readonly HttpClient _http;
        public readonly QsoRepository Qsos;
        public readonly UploadQueueRepository Queue;
        public readonly ManualClock Clock = new(Now);
        public readonly List<JsonElement> Posts = [];
        public readonly List<string> Paths = [];
        public readonly List<string?> Authorizations = [];
        public readonly IClubLogStopStore Stops = new MemoryClubLogStopStore();
        public ClubLogUploadService Worker;
        public HttpStatusCode Code = HttpStatusCode.Created;
        public string Reply = Created;
        public int? RetryAfterSeconds;

        public Rig()
        {
            var db = SqliteDatabase.InMemory(out _keepAlive);
            Qsos = new QsoRepository(db);
            Queue = new UploadQueueRepository(db);
            _http = HttpFactory.Create("W7LIT", new Handler(async (req, ct) =>
            {
                var body = await req.Content!.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(body);
                Posts.Add(doc.RootElement.Clone());
                Paths.Add(req.RequestUri!.AbsolutePath);
                Authorizations.Add(req.Headers.Authorization?.ToString());
                req.Content!.Headers.ContentType!.MediaType.Should().Be("application/json");
                req.Headers.UserAgent.ToString().Should().Contain("(W7LIT)");
                var response = new HttpResponseMessage(Code) { Content = new StringContent(Reply) };
                if (RetryAfterSeconds is { } seconds) response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
                return response;
            }));
            Worker = NewWorker();
        }

        public ClubLogUploadService NewWorker() =>
            new(new ClubLogRealtimeClient(_http), Qsos, Queue, Clock, (wait, _) => { Clock.Advance(wait); return Task.CompletedTask; }, Stops);

        public long Contact(string call, string profile = "home", string station = "W7LIT")
        {
            var id = Qsos.Insert(new QsoRecord { ProfileId = profile, StationCallsign = station, Call = call, Band = "20m", Mode = "FT8", QsoDateOn = Now });
            Queue.Enqueue(id, ClubLogUploadService.Target, Now);
            return id;
        }

        public Task<int> Run(string token = "cl_example") =>
            Worker.ProcessDueAsync("home", "W7LIT", token, TestContext.Current.CancellationToken);

        public void Dispose()
        {
            _http.Dispose();
            _keepAlive.Dispose();
        }
    }

    [Fact]
    public async Task ProcessDueAsync_Stored_SendsBearerAndAdifAndPersistsQsoId()
    {
        using var r = new Rig();
        var id = r.Contact("K1ABC");
        (await r.Run()).Should().Be(1);
        r.Paths.Should().Equal("/api/v1/qso");
        r.Authorizations.Should().Equal("Bearer cl_example");
        var post = r.Posts.Should().ContainSingle().Subject;
        post.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["call", "adif"]);
        post.GetProperty("call").GetString().Should().Be("W7LIT");
        post.GetProperty("adif").GetString()!.TrimEnd().Should().ContainEquivalentOf("<call:5>K1ABC").And.EndWithEquivalentOf("<eor>");
        r.Queue.All().Should().BeEmpty();
        r.Qsos.Get(id)!.ClubLogQsoId.Should().Be(123);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("updated")]
    public async Task ProcessDueAsync_Existing_CountsAsStored(string status)
    {
        using var r = new Rig { Code = HttpStatusCode.OK, Reply = JsonSerializer.Serialize(new { status, qsoid = 456 }) };
        var id = r.Contact("K1ABC");
        (await r.Run()).Should().Be(1);
        r.Queue.All().Should().BeEmpty();
        r.Qsos.Get(id)!.ClubLogQsoId.Should().Be(456);
    }

    [Fact]
    public async Task ProcessDueAsync_BatchPartialRejection_MatchesResultsAndPreservesOtherProfiles()
    {
        using var r = new Rig { Code = HttpStatusCode.OK, Reply = """
            {"results":[{"status":"created","qsoid":1},{"status":"rejected","message":"Bad date"},{"status":"duplicate","qsoid":3}]}
            """ };
        var first = r.Contact("K1ABC");
        var rejected = r.Contact("K2ABC");
        var other = r.Contact("K3ABC", "portable");
        var last = r.Contact("K4ABC");
        (await r.Run()).Should().Be(2);
        r.Paths.Should().Equal("/api/v1/qso/batch");
        r.Posts[0].GetProperty("qsos").GetArrayLength().Should().Be(3);
        r.Qsos.Get(first)!.ClubLogQsoId.Should().Be(1);
        r.Qsos.Get(rejected)!.ClubLogQsoId.Should().BeNull();
        r.Qsos.Get(last)!.ClubLogQsoId.Should().Be(3);
        r.Queue.All().Should().ContainSingle().Which.QsoId.Should().Be(other);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task ProcessDueAsync_Refused_StopsAcrossRestart(HttpStatusCode code)
    {
        using var r = new Rig { Code = code, Reply = Unauthorized };
        r.Contact("K1ABC");
        (await r.Run()).Should().Be(0);
        r.Stops.Load("home").Should().NotBeNull();
        r.Worker = r.NewWorker();
        (await r.Run()).Should().Be(0);
        r.Posts.Should().ContainSingle();
        r.Queue.All().Should().ContainSingle();
        r.Worker.Status.Message.Should().Contain("Invalid token");
    }

    [Fact]
    public async Task ProcessDueAsync_TokenChangedInSameInstance_Resumes()
    {
        using var r = new Rig { Code = HttpStatusCode.Unauthorized, Reply = Unauthorized };
        r.Contact("K1ABC");
        await r.Run();
        r.Code = HttpStatusCode.Created;
        r.Reply = Created;
        (await r.Run("cl_new")).Should().Be(1);
        r.Stops.Load("home").Should().BeNull();
    }

    [Fact]
    public async Task ProcessDueAsync_Rejected_OnlyDropsQueueItem()
    {
        using var r = new Rig { Code = HttpStatusCode.UnprocessableEntity, Reply = """{"error":{"message":"Bad date"}}""" };
        var id = r.Contact("K1ABC");
        await r.Run();
        r.Queue.All().Should().BeEmpty();
        r.Qsos.Get(id).Should().NotBeNull();
        r.Worker.Status.Message.Should().Contain("Bad date");
    }

    [Fact]
    public async Task ProcessDueAsync_TestMode_DoesNotAcknowledgeOrRetryWithoutNewToken()
    {
        using var r = new Rig { Reply = """{"status":"created","qsoid":null,"test_mode":true,"message":"Test mode"}""" };
        var id = r.Contact("K1ABC");
        (await r.Run()).Should().Be(0);
        await r.Run();
        r.Posts.Should().ContainSingle();
        r.Qsos.Get(id)!.ClubLogQsoId.Should().BeNull();
        r.Queue.All().Should().ContainSingle();
    }

    [Fact]
    public async Task ProcessDueAsync_RateLimit_RespectsFullRetryAfterAcrossRestart()
    {
        using var r = new Rig { Code = HttpStatusCode.TooManyRequests, RetryAfterSeconds = 3600 };
        r.Contact("K1ABC");
        await r.Run();
        r.Stops.Load("home")!.RetryAfterUtc.Should().Be(Now.AddHours(1));
        r.Worker = r.NewWorker();
        r.Contact("K2ABC");
        r.Clock.Advance(TimeSpan.FromMinutes(59));
        await r.Run("cl_new");
        r.Posts.Should().ContainSingle();
        r.Clock.Advance(TimeSpan.FromMinutes(1));
        r.Code = HttpStatusCode.OK;
        r.Reply = """{"results":[{"status":"created","qsoid":1},{"status":"created","qsoid":2}]}""";
        (await r.Run()).Should().Be(2);
        r.Queue.All().Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessDueAsync_ServerError_StaysQueuedWithBackoffAndRedactsToken()
    {
        using var r = new Rig { Code = HttpStatusCode.InternalServerError, Reply = """{"error":{"message":"cl_example"}}""" };
        r.Contact("K1ABC");
        await r.Run();
        r.Queue.All().Should().ContainSingle().Which.NextTryUtc.Should().BeAfter(Now);
        r.Worker.Status.Message.Should().NotContain("cl_example");
    }

    [Theory]
    [InlineData("""{"results":[{"status":"created","qsoid":1}]}""", false)]
    [InlineData("""{"results":[{"status":"created","qsoid":1},{}]}""", false)]
    [InlineData("""{"test_mode":true,"results":[{"status":"created","qsoid":1},{"status":"created","qsoid":2}]}""", true)]
    [InlineData("""{"results":[{"status":"created","qsoid":1},{"test_mode":true}]}""", true)]
    public async Task ProcessDueAsync_UnconfirmedBatch_KeepsEveryContact(string reply, bool stopped)
    {
        using var r = new Rig { Code = HttpStatusCode.OK, Reply = reply };
        var first = r.Contact("K1ABC");
        r.Contact("K2ABC");
        (await r.Run()).Should().Be(0);
        r.Worker.Stopped.Should().Be(stopped);
        r.Qsos.Get(first)!.ClubLogQsoId.Should().BeNull();
        r.Queue.All().Should().HaveCount(2);
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
