// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ft8Client.Core;
using Ft8Client.Integrations.Qrz;

namespace Ft8Client.Integrations.Lookup;

/// <summary>
/// HamQTH's free callbook (API v2, https://www.hamqth.com/developers). Lookups need a free HamQTH account: either an API
/// key (<c>hqk_…</c>, sent as is) or the HamQTH callsign and password, which log in once for a token kept for its hour.
/// HamQTH asks programs that use its data to say so where users can see it ("Data provided by HamQTH.com").
/// </summary>
public sealed class HamQthClient(HttpClient http, Func<(string User, string Secret)?> credentials, Func<DateTime> utcNow, Uri? endpoint = null)
    : ICallsignSource
{
    /// <summary>The production endpoint.</summary>
    public static readonly Uri DefaultEndpoint = new("https://www.hamqth.com/api/v2/");

    /// <summary>How an API key starts; anything else in the password box is a password.</summary>
    public const string KeyPrefix = "hqk_";

    private readonly Uri _endpoint = endpoint ?? DefaultEndpoint;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private DateTime _tokenExpiresUtc;

    /// <summary>True when <paramref name="secret"/> is an API key rather than a password.</summary>
    public static bool IsApiKey(string? secret) => secret?.Trim().StartsWith(KeyPrefix, StringComparison.Ordinal) == true;

    /// <inheritdoc />
    public bool CanLookUp(string call) => credentials() is not null;

    /// <summary>Checks the login or key; throws <see cref="CallsignLookupException"/> when it is refused or HamQTH is down.</summary>
    public async Task TestAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _token = null;
            var bearer = await BearerAsync(ct).ConfigureAwait(false);
            // A key is only checked by using it: look up the HamQTH author's own call, which is always there.
            if (IsApiKey(bearer)) await GetAsync("callbook/OK2CQR", bearer, ct).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<QrzLookupResult?> LookupAsync(string call, CancellationToken ct)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var path = "callbook/" + Uri.EscapeDataString(call.Trim().ToUpperInvariant()) + "?appname=" + AppInfo.Id;
            for (var attempt = 0; ; attempt++)
            {
                var bearer = await BearerAsync(ct).ConfigureAwait(false);
                try
                {
                    var doc = await GetAsync(path, bearer, ct).ConfigureAwait(false);
                    if (doc is null) return null;
                    using (doc) return Map(doc.RootElement);
                }
                catch (CallsignLookupException ex) when (ex.IsAuth && attempt == 0 && !IsApiKey(bearer))
                {
                    // The hour-long token ran out early (HamQTH restarted): log in again once.
                    _token = null;
                }
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<string> BearerAsync(CancellationToken ct)
    {
        var c = credentials() ?? throw new CallsignLookupException("HamQTH login is not set.", isAuth: true);
        if (IsApiKey(c.Secret)) return c.Secret.Trim();
        if (_token is not null && utcNow() < _tokenExpiresUtc) return _token;
        _token = null;
        using var resp = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, new Uri(_endpoint, "login"))
        {
            Content = JsonContent.Create(new { callsign = c.User.Trim(), password = c.Secret }),
        }, ct).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.Unauthorized)
            throw new CallsignLookupException("HamQTH refused the callsign or password.", isAuth: true);
        if (resp.StatusCode == HttpStatusCode.TooManyRequests)
            throw new CallsignLookupException(TooManyMessage(resp), isAuth: true);
        if (!resp.IsSuccessStatusCode) throw new CallsignLookupException($"HamQTH login answered HTTP {(int)resp.StatusCode}.");
        using var doc = await ReadJsonAsync(resp, ct).ConfigureAwait(false);
        var root = doc.RootElement;
        var token = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String
            ? t.GetString() : null;
        if (string.IsNullOrWhiteSpace(token)) throw new CallsignLookupException("HamQTH login returned no token.");
        var seconds = root.TryGetProperty("expiresIn", out var e) && e.TryGetInt32(out var s) && s > 0 ? s : 3600;
        // Renew a minute early so a lookup never goes out with a token about to lapse.
        _tokenExpiresUtc = utcNow() + TimeSpan.FromSeconds(Math.Max(60, seconds - 60));
        _token = token;
        return token;
    }

    // Null for 404 (not in the callbook).
    private async Task<JsonDocument?> GetAsync(string path, string bearer, CancellationToken ct)
    {
        using var resp = await SendAsync(() =>
        {
            var req = new HttpRequestMessage(HttpMethod.Get, new Uri(_endpoint, path));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            return req;
        }, ct).ConfigureAwait(false);
        switch (resp.StatusCode)
        {
            case HttpStatusCode.NotFound:
                return null;
            case HttpStatusCode.Unauthorized:
                throw new CallsignLookupException(IsApiKey(bearer)
                    ? "HamQTH did not accept the API key. Make a new one in your HamQTH settings."
                    : "HamQTH refused the callsign or password.", isAuth: true);
            case HttpStatusCode.TooManyRequests:
                throw new CallsignLookupException(TooManyMessage(resp), isAuth: true);
        }
        if (!resp.IsSuccessStatusCode) throw new CallsignLookupException($"HamQTH answered HTTP {(int)resp.StatusCode}.");
        return await ReadJsonAsync(resp, ct).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> make, CancellationToken ct)
    {
        try
        {
            using var req = make();
            return await http.SendAsync(req, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new CallsignLookupException($"HamQTH is unreachable: {ex.Message}", inner: ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new CallsignLookupException("HamQTH did not answer in time.", inner: ex);
        }
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new CallsignLookupException("HamQTH returned unreadable data.", inner: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new CallsignLookupException($"HamQTH is unreachable: {ex.Message}", inner: ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new CallsignLookupException("HamQTH did not answer in time.", inner: ex);
        }
    }

    private static string TooManyMessage(HttpResponseMessage resp)
    {
        var wait = resp.Headers.RetryAfter?.Delta;
        return wait is { } w
            ? $"HamQTH paused logins after wrong passwords; it allows another in {Math.Max(1, (int)Math.Ceiling(w.TotalMinutes))} min."
            : "HamQTH paused logins after wrong passwords.";
    }

    private static QrzLookupResult Map(JsonElement r)
    {
        if (r.ValueKind != JsonValueKind.Object) throw new CallsignLookupException("HamQTH returned unreadable data.");
        var loc = Obj(r, "location");
        var region = Obj(r, "region");
        var qsl = Obj(r, "qsl");
        return new QrzLookupResult
        {
            Call = Str(r, "callsign") ?? string.Empty,
            Name = Str(r, "name"),
            Nickname = Str(r, "nick"),
            City = Str(r, "qth"),
            State = Str(region, "usState"),
            County = Str(region, "usCounty"),
            Country = Str(r, "country"),
            Grid = Str(loc, "grid"),
            Lat = Num(loc, "lat"),
            Lon = Num(loc, "lon"),
            Dxcc = Int(r, "dxcc"),
            CqZone = Int(r, "cq"),
            ItuZone = Int(r, "itu"),
            GmtOffset = Num(r, "utcOffset"),
            QslManager = Str(qsl, "via"),
            Lotw = Bool(qsl, "lotw"),
            Eqsl = Bool(qsl, "eqsl"),
            PaperQsl = Bool(qsl, "direct") is true || Bool(qsl, "bureau") is true ? true
                : Bool(qsl, "direct") is false && Bool(qsl, "bureau") is false ? false : null,
            ImageUrl = Str(r, "picture") is { } p && p.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? p : null,
        };
    }

    private static JsonElement? Obj(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static string? Str(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            && v.GetString()?.Trim() is { Length: > 0 } s ? s : null;

    private static double? Num(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d
            : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : null
            : null;

    private static int? Int(JsonElement? e, string name) => Num(e, name) is { } d && d == Math.Floor(d) && Math.Abs(d) < 100_000 ? (int)d : null;

    private static bool? Bool(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null }
            : null;
}
