// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Net;
using Ft8Client.Core.Time;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Integrations.Fakes;
using Ft8Client.Integrations.Lookup;
using Ft8Client.Integrations.Net;
using Ft8Client.Integrations.Qrz;

namespace Ft8Client.Integrations.Tests;

/// <summary>The free lookups (callook.info, HamQTH) and QRZ's "no XML subscription" answers, against in-process fakes.</summary>
public sealed class CallsignLookupTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("costas-lookup-").FullName;
    private readonly ManualClock _clock = new(new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc));
    private readonly FakeQrzServer _qrz = new("ABCD-1234-ABCD-1234", "W7LIT");
    private readonly FakeFreeLookupServer _server;
    private readonly HttpClient _http;

    public CallsignLookupTests()
    {
        _server = new FakeFreeLookupServer { Fallback = _qrz };
        _server.AddUs("W1JDD", "DICK, JOSHUA", "NEWINGTON, CT 06111", "FN31pr", "EXTRA", lat: "41.714707", lon: "-72.728411");
        _server.AddUs("W1AW", "ARRL HQ OPERATORS CLUB", "NEWINGTON, CT 06111", "FN31pr", "", "CLUB");
        _server.AddUs("KP4AA", "RIVERA, ANA M", "SAN JUAN, PR 00901", "FK68", "TECHNICIAN PLUS");
        _server.AddHamQth("OK2CQR", "Petr Hlozek", "Neratovice", "Czech Republic", "JO70GG", 503, nick: "Petr", lotw: true,
            picture: "https://www.hamqth.com/userfiles/ok2cqr.jpg");
        _http = HttpFactory.Create("W7LIT", _server);
    }

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
        _qrz.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CallookClient Callook(HttpClient? http = null) => new(http ?? _http);

    private HamQthClient HamQth(string user = "OK1TEST", string secret = "secret", HttpClient? http = null) =>
        new(http ?? _http, () => (user, secret), () => _clock.UtcNow);

    [Theory]
    [InlineData("K1ABC", true)]
    [InlineData("W1AW", true)]
    [InlineData("N0A", true)]
    [InlineData("AA1A", true)]
    [InlineData("AL7XX", true)]
    [InlineData("KP4ABC", true)]
    [InlineData("KH6XYZ", true)]
    [InlineData("k1abc", true)]
    [InlineData("K1ABC/P", true)]
    [InlineData("VE3/K1ABC", true)]
    [InlineData("AM1A", false)]
    [InlineData("DL1ABC", false)]
    [InlineData("VE3ABC", false)]
    [InlineData("2E0ABC", false)]
    [InlineData("WA6ABCD", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void IsFcc_Call_TrueOnlyForUsShapes(string call, bool expected) => UsCallsign.IsFcc(call).Should().Be(expected);

    [Fact]
    public async Task Callook_Person_MapsNameCityStateGridAndClass()
    {
        var r = (await Callook().LookupAsync("W1JDD", Ct))!;

        r.Call.Should().Be("W1JDD");
        r.Name.Should().Be("Joshua Dick");
        r.City.Should().Be("Newington");
        r.State.Should().Be("CT");
        r.Grid.Should().Be("FN31pr");
        r.Lat.Should().BeApproximately(41.714707, 1e-6);
        r.Lon.Should().BeApproximately(-72.728411, 1e-6);
        r.LicenseClass.Should().Be("E");
        r.Country.Should().BeNull("the country comes from the country file, which knows KP4 from W");
        _server.Requests.Should().Equal("callook.info/W1JDD/json");
        _server.LastUserAgent.Should().StartWith("Costas/").And.EndWith("(W7LIT)");
    }

    [Fact]
    public async Task Callook_ClubAndTechnicianPlus_KeepClubNameAndMapClass()
    {
        (await Callook().LookupAsync("W1AW", Ct))!.Name.Should().Be("ARRL HQ OPERATORS CLUB");
        (await Callook().LookupAsync("W1AW", Ct))!.LicenseClass.Should().BeNull("a club has no class");
        var pr = (await Callook().LookupAsync("KP4AA", Ct))!;
        pr.Name.Should().Be("Ana M Rivera");
        pr.LicenseClass.Should().Be("T");
        pr.State.Should().Be("PR");
    }

    [Fact]
    public async Task Callook_Invalid_ReturnsNull()
    {
        (await Callook().LookupAsync("K9ZZZ", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Callook_PortableCall_LooksUpTheHomeCall()
    {
        (await Callook().LookupAsync("VE3/W1JDD", Ct))!.Name.Should().Be("Joshua Dick");
        _server.Requests.Should().Equal("callook.info/W1JDD/json");
    }

    [Fact]
    public async Task Callook_OldCallOfSomeoneWithANewOne_IsNotThatStation()
    {
        _server.AddUs("KC1OLD", "SMITH, JO", "BOSTON, MA 02101", "FN42", currentCall: "W1NEW");

        (await Callook().LookupAsync("KC1OLD", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Callook_NonUsCall_NotSent()
    {
        Callook().CanLookUp("DL1ABC").Should().BeFalse();
        (await Callook().LookupAsync("DL1ABC", Ct)).Should().BeNull();
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Callook_Updating_ThrowsSoNothingIsCachedAsAMiss()
    {
        _server.CallookUpdating = true;
        var ex = await FluentActions.Awaiting(() => Callook().LookupAsync("W1JDD", Ct)).Should().ThrowAsync<CallsignLookupException>();
        ex.Which.Message.Should().Be("callook.info is updating its database.");
        ex.Which.IsAuth.Should().BeFalse();
    }

    [Fact]
    public async Task Callook_HttpError_Throws()
    {
        _server.CallookStatus = HttpStatusCode.BadGateway;
        (await FluentActions.Awaiting(() => Callook().LookupAsync("W1JDD", Ct)).Should().ThrowAsync<CallsignLookupException>())
            .Which.Message.Should().Be("callook.info answered HTTP 502.");
    }

    [Fact]
    public async Task Callook_NotJson_ThrowsUnreadable()
    {
        _server.CallookGarbage = true;
        (await FluentActions.Awaiting(() => Callook().LookupAsync("W1JDD", Ct)).Should().ThrowAsync<CallsignLookupException>())
            .Which.Message.Should().Be("callook.info returned unreadable data.");
    }

    [Fact]
    public async Task Callook_NetworkDown_ThrowsUnreachable()
    {
        _server.Unreachable.Add("callook.info");
        (await FluentActions.Awaiting(() => Callook().LookupAsync("W1JDD", Ct)).Should().ThrowAsync<CallsignLookupException>())
            .Which.Message.Should().StartWith("callook.info is unreachable");
    }

    [Fact]
    public async Task Callook_NeverAnswers_TimesOut()
    {
        _server.Hang.Add("callook.info");
        using var http = HttpFactory.Create("W7LIT", _server, TimeSpan.FromMilliseconds(200));
        (await FluentActions.Awaiting(() => Callook(http).LookupAsync("W1JDD", Ct)).Should().ThrowAsync<CallsignLookupException>())
            .Which.Message.Should().Be("callook.info did not answer in time.");
    }

    [Fact]
    public async Task HamQth_Password_LogsInOnceAndMapsFields()
    {
        var hq = HamQth();
        var r = (await hq.LookupAsync("OK2CQR", Ct))!;
        await hq.LookupAsync("OK2CQR", Ct);

        _server.HamQthLogins.Should().Be(1, "the token is kept for its hour");
        r.Name.Should().Be("Petr Hlozek");
        r.Nickname.Should().Be("Petr");
        r.City.Should().Be("Neratovice");
        r.Country.Should().Be("Czech Republic");
        r.Grid.Should().Be("JO70GG");
        r.Dxcc.Should().Be(503);
        r.CqZone.Should().Be(15);
        r.ItuZone.Should().Be(28);
        r.GmtOffset.Should().Be(1.0);
        r.Lotw.Should().BeTrue();
        r.Eqsl.Should().BeFalse();
        r.PaperQsl.Should().BeTrue();
        r.ImageUrl.Should().Be("https://www.hamqth.com/userfiles/ok2cqr.jpg");
        _server.Requests.Should().Contain("www.hamqth.com/api/v2/callbook/OK2CQR?appname=Costas");
    }

    [Fact]
    public async Task HamQth_TokenLapses_LogsInAgain()
    {
        var hq = HamQth();
        await hq.LookupAsync("OK2CQR", Ct);
        _clock.Advance(TimeSpan.FromMinutes(59.5));
        await hq.LookupAsync("OK2CQR", Ct);

        _server.HamQthLogins.Should().Be(2, "a token about to lapse is renewed before use");
    }

    [Fact]
    public async Task HamQth_TokenForgottenByServer_LogsInAgainOnce()
    {
        var hq = HamQth();
        await hq.LookupAsync("OK2CQR", Ct);
        _server.ExpireTokens();

        (await hq.LookupAsync("OK2CQR", Ct))!.Name.Should().Be("Petr Hlozek");
        _server.HamQthLogins.Should().Be(2);
    }

    [Fact]
    public async Task HamQth_ApiKey_SentAsBearerWithoutLogin()
    {
        (await HamQth(string.Empty, _server.HamQthKey).LookupAsync("OK2CQR", Ct))!.Name.Should().Be("Petr Hlozek");
        _server.HamQthLogins.Should().Be(0);
        HamQthClient.IsApiKey(" hqk_abc ").Should().BeTrue();
        HamQthClient.IsApiKey("password").Should().BeFalse();
        HamQthClient.IsApiKey(null).Should().BeFalse();
    }

    [Fact]
    public async Task HamQth_WrongPassword_ThrowsAuth()
    {
        var ex = (await FluentActions.Awaiting(() => HamQth(secret: "bad").LookupAsync("OK2CQR", Ct)).Should().ThrowAsync<CallsignLookupException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.Message.Should().Be("HamQTH refused the callsign or password.");
    }

    [Fact]
    public async Task HamQth_RevokedKey_ThrowsAuthWithoutLoggingIn()
    {
        var ex = (await FluentActions.Awaiting(() => HamQth(string.Empty, "hqk_revoked").LookupAsync("OK2CQR", Ct)).Should().ThrowAsync<CallsignLookupException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.Message.Should().StartWith("HamQTH did not accept the API key");
        _server.Requests.Should().ContainSingle("a key is not retried");
    }

    [Fact]
    public async Task HamQth_LoginsPausedAfterWrongPasswords_SaysHowLong()
    {
        _server.HamQthLoginPausedFor = TimeSpan.FromSeconds(600);
        var ex = (await FluentActions.Awaiting(() => HamQth().LookupAsync("OK2CQR", Ct)).Should().ThrowAsync<CallsignLookupException>()).Which;
        ex.IsAuth.Should().BeTrue("logging in again would only extend the pause");
        ex.Message.Should().Contain("10 min");
    }

    [Fact]
    public async Task HamQth_NotInCallbook_ReturnsNull()
    {
        (await HamQth().LookupAsync("ZZ9ZZZ", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task HamQth_PortableCall_EncodedAndFindsHome()
    {
        (await HamQth().LookupAsync("OK2CQR/P", Ct))!.Call.Should().Be("OK2CQR");
        _server.Requests.Should().Contain("www.hamqth.com/api/v2/callbook/OK2CQR%2FP?appname=Costas");
    }

    [Fact]
    public async Task HamQth_ServiceDown_ThrowsNotAuth()
    {
        _server.HamQthStatus = HttpStatusCode.ServiceUnavailable;
        var ex = (await FluentActions.Awaiting(() => HamQth().LookupAsync("OK2CQR", Ct)).Should().ThrowAsync<CallsignLookupException>()).Which;
        ex.IsAuth.Should().BeFalse();
    }

    [Fact]
    public async Task HamQth_NeverAnswers_TimesOut()
    {
        _server.Hang.Add("www.hamqth.com");
        using var http = HttpFactory.Create("W7LIT", _server, TimeSpan.FromMilliseconds(200));
        (await FluentActions.Awaiting(() => HamQth(http: http).LookupAsync("OK2CQR", Ct)).Should().ThrowAsync<CallsignLookupException>())
            .Which.Message.Should().Be("HamQTH did not answer in time.");
    }

    [Fact]
    public async Task HamQth_TestAsync_KeyCheckedByUsingIt()
    {
        await HamQth(string.Empty, _server.HamQthKey).TestAsync(Ct);
        await FluentActions.Awaiting(() => HamQth(string.Empty, "hqk_nope").TestAsync(Ct)).Should().ThrowAsync<CallsignLookupException>();
        await FluentActions.Awaiting(() => HamQth(secret: "nope").TestAsync(Ct)).Should().ThrowAsync<CallsignLookupException>();
    }

    [Fact]
    public void HamQth_NoLogin_CannotLookUp()
    {
        new HamQthClient(_http, () => null, () => _clock.UtcNow).CanLookUp("OK2CQR").Should().BeFalse();
    }

    [Fact]
    public async Task Free_UsAndForeignCalls_GoToTheRightService()
    {
        var free = new FreeCallsignSource(Callook(), HamQth());

        (await free.LookupAsync("W1JDD", Ct))!.Name.Should().Be("Joshua Dick");
        (await free.LookupAsync("OK2CQR", Ct))!.Name.Should().Be("Petr Hlozek");

        _server.Requests.Where(r => r.StartsWith("www.hamqth.com/api/v2/callbook", StringComparison.Ordinal)).Should().ContainSingle();
    }

    [Fact]
    public async Task Free_UsCallCallookDoesNotKnow_TriesHamQth()
    {
        _server.AddHamQth("K9NEW", "New Ham", "Chicago", "United States", "EN61");
        (await new FreeCallsignSource(Callook(), HamQth()).LookupAsync("K9NEW", Ct))!.Name.Should().Be("New Ham");
    }

    [Fact]
    public async Task Free_CallookDownWithoutHamQth_Throws()
    {
        _server.CallookStatus = HttpStatusCode.ServiceUnavailable;
        var free = new FreeCallsignSource(Callook(), null);
        await FluentActions.Awaiting(() => free.LookupAsync("W1JDD", Ct)).Should().ThrowAsync<CallsignLookupException>();
        free.CanLookUp("OK2CQR").Should().BeFalse();
        (await free.LookupAsync("OK2CQR", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Qrz_NonSubscriberLogin_ThrowsNeedsSubscription()
    {
        _qrz.NonSubscriber = true;
        _qrz.AddLookup("K1ABC", "Ann Jones");
        var ex = (await FluentActions.Awaiting(() => new QrzXmlClient(_http, () => ("user", "pass")).LookupAsync("K1ABC", Ct))
            .Should().ThrowAsync<QrzException>()).Which;
        ex.NeedsSubscription.Should().BeTrue();
        ex.IsAuth.Should().BeFalse();
        ex.Message.Should().Be(QrzXmlClient.NoSubscriptionMessage);
    }

    [Theory]
    [InlineData("Not Authorized")]
    [InlineData("A subscription is required to access the complete record.")]
    public async Task Qrz_LookupSaysNoSubscription_ThrowsNeedsSubscription(string error)
    {
        _qrz.LookupError = error;
        (await FluentActions.Awaiting(() => new QrzXmlClient(_http, () => ("user", "pass")).LookupAsync("K1ABC", Ct))
            .Should().ThrowAsync<QrzException>()).Which.NeedsSubscription.Should().BeTrue();
    }

    [Fact]
    public async Task Qrz_WrongPassword_SaysRefused()
    {
        var ex = (await FluentActions.Awaiting(() => new QrzXmlClient(_http, () => ("user", "bad")).LookupAsync("K1ABC", Ct))
            .Should().ThrowAsync<QrzException>()).Which;
        ex.IsAuth.Should().BeTrue();
        ex.Message.Should().Be("QRZ refused the username or password (Username/password incorrect).");
    }

    [Fact]
    public async Task LookupService_SourceCannotLookUp_NothingAskedOrCached()
    {
        var cache = new CallsignCacheRepository(new SqliteDatabase(Path.Combine(_dir, "log.db")));
        var svc = new CallsignLookupService(new FreeCallsignSource(Callook(), null), cache, _clock);

        (await svc.LookupAsync("DL1ABC", Ct)).Should().BeNull();

        cache.GetFresh("DL1ABC", _clock.UtcNow).Should().BeNull();
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task LookupService_CallookMiss_CachedAndDeleteMissesForgetsIt()
    {
        var cache = new CallsignCacheRepository(new SqliteDatabase(Path.Combine(_dir, "log.db")));
        var svc = new CallsignLookupService(Callook(), cache, _clock);
        await svc.LookupAsync("K9ZZZ", Ct);
        await svc.LookupAsync("W1JDD", Ct);
        cache.GetFresh("K9ZZZ", _clock.UtcNow)!.Found.Should().BeFalse();

        cache.DeleteMisses().Should().Be(1);

        cache.GetFresh("K9ZZZ", _clock.UtcNow).Should().BeNull();
        cache.GetFresh("W1JDD", _clock.UtcNow)!.Found.Should().BeTrue("found entries stay");
    }

    [Theory]
    [InlineData("JONES, ANN", "Ann Jones")]
    [InlineData("O'BRIEN, MARY K", "Mary K O'Brien")]
    [InlineData("SINGLE", "Single")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void PersonName_FccOrder_FirstLast(string? fcc, string? expected) => CallookClient.PersonName(fcc).Should().Be(expected);

    [Theory]
    [InlineData("NEWINGTON, CT 06111", "Newington", "CT")]
    [InlineData("SALT LAKE CITY, UT 84101-1234", "Salt Lake City", "UT")]
    [InlineData("APO, AE 09001", "Apo", "AE")]
    [InlineData("NO COMMA HERE", null, null)]
    [InlineData("", null, null)]
    public void CityState_FccLine_Split(string line, string? city, string? state) =>
        CallookClient.CityState(line).Should().Be((city, state));
}
