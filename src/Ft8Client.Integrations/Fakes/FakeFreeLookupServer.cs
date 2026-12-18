// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ft8Client.Integrations.Fakes;

/// <summary>
/// An in-process stand-in for callook.info and HamQTH's API v2, for tests. Answers in the shapes their documentation shows
/// (checked 2026-12-17): callook's <c>status</c> VALID/INVALID/UPDATING, HamQTH's bearer tokens, 401, 404 and 429.
/// Requests to any other host go to <see cref="Fallback"/> (the fake QRZ server) or get 404.
/// </summary>
public sealed class FakeFreeLookupServer : HttpMessageHandler
{
    private readonly object _gate = new();
    private readonly Dictionary<string, JsonObject> _us = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, JsonObject> _hamQth = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _tokens = new(StringComparer.Ordinal);
    private HttpMessageInvoker? _fallback;
    private int _nextToken;

    /// <summary>The HamQTH callsign and password accepted at login.</summary>
    public (string User, string Password) HamQthLogin { get; set; } = ("OK1TEST", "secret");

    /// <summary>The HamQTH API key accepted.</summary>
    public string HamQthKey { get; set; } = "hqk_" + new string('a', 64);

    /// <summary>Seconds HamQTH says a token lasts.</summary>
    public int TokenSeconds { get; set; } = 3600;

    /// <summary>callook.info is loading the FCC's daily data and answers UPDATING.</summary>
    public bool CallookUpdating { get; set; }

    /// <summary>When set, callook.info answers with this HTTP status.</summary>
    public HttpStatusCode? CallookStatus { get; set; }

    /// <summary>callook.info answers with a body that is not JSON.</summary>
    public bool CallookGarbage { get; set; }

    /// <summary>When set, every HamQTH request answers with this HTTP status.</summary>
    public HttpStatusCode? HamQthStatus { get; set; }

    /// <summary>When set, a HamQTH login answers 429 with this Retry-After.</summary>
    public TimeSpan? HamQthLoginPausedFor { get; set; }

    /// <summary>Requests to these hosts never answer until cancelled (a service that hangs).</summary>
    public HashSet<string> Hang { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Requests to these hosts fail as if the network were down.</summary>
    public HashSet<string> Unreachable { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every request, as host and path with query.</summary>
    public List<string> Requests { get; } = [];

    /// <summary>Number of HamQTH logins that gave a token.</summary>
    public int HamQthLogins { get; private set; }

    /// <summary>The User-Agent of the last request.</summary>
    public string? LastUserAgent { get; private set; }

    /// <summary>Handler for any other host (the fake QRZ server); null answers 404.</summary>
    public HttpMessageHandler? Fallback
    {
        set => _fallback = value is null ? null : new HttpMessageInvoker(value, disposeHandler: false);
    }

    /// <summary>Adds a US licence to callook.info. <paramref name="name"/> is the FCC's <c>LAST, FIRST</c>.</summary>
    public void AddUs(string call, string name, string line2, string grid = "", string operClass = "EXTRA", string type = "PERSON",
                      string? currentCall = null, string lat = "41.7", string lon = "-72.7")
    {
        lock (_gate)
        {
            _us[call] = new JsonObject
            {
                ["status"] = "VALID",
                ["type"] = type,
                ["current"] = new JsonObject { ["callsign"] = currentCall ?? call, ["operClass"] = operClass },
                ["previous"] = new JsonObject { ["callsign"] = currentCall is null ? "" : call, ["operClass"] = "" },
                ["name"] = name,
                ["address"] = new JsonObject { ["line1"] = "1 MAIN ST", ["line2"] = line2, ["attn"] = "" },
                ["location"] = new JsonObject { ["latitude"] = lat, ["longitude"] = lon, ["gridsquare"] = grid },
            };
        }
    }

    /// <summary>Adds a station to HamQTH's callbook, as its API v2 answers it.</summary>
    public void AddHamQth(string call, string? name, string? qth, string? country, string? grid, int? dxcc = null, string? nick = null,
                          string? usState = null, bool? lotw = null, string? picture = null)
    {
        lock (_gate)
        {
            _hamQth[call] = new JsonObject
            {
                ["callsign"] = call,
                ["nick"] = nick,
                ["name"] = name,
                ["qth"] = qth,
                ["dxcc"] = dxcc,
                ["country"] = country,
                ["cq"] = 15,
                ["itu"] = 28,
                ["utcOffset"] = 1.0,
                ["location"] = grid is null ? null : new JsonObject { ["lat"] = 50.25, ["lon"] = 14.51, ["grid"] = grid },
                ["region"] = new JsonObject { ["usState"] = usState, ["usCounty"] = null },
                ["qsl"] = new JsonObject { ["via"] = null, ["bureau"] = true, ["direct"] = true, ["lotw"] = lotw, ["eqsl"] = false },
                ["picture"] = picture,
            };
        }
    }

    /// <summary>Forgets every token, as if HamQTH restarted, so the next lookup with one gets 401.</summary>
    public void ExpireTokens()
    {
        lock (_gate) _tokens.Clear();
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        lock (_gate)
        {
            Requests.Add(uri.Host + uri.PathAndQuery);
            LastUserAgent = request.Headers.UserAgent.ToString();
        }
        if (Unreachable.Contains(uri.Host)) throw new HttpRequestException("No such host is known.");
        if (Hang.Contains(uri.Host))
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        }
        if (uri.Host == "callook.info") return Callook(uri);
        if (uri.Host == "www.hamqth.com") return await HamQthAsync(request, cancellationToken).ConfigureAwait(false);
        if (_fallback is not null) return await _fallback.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Callook(Uri uri)
    {
        if (CallookStatus is { } status) return new HttpResponseMessage(status);
        if (CallookGarbage) return Json("<html>Bad gateway</html>");
        if (CallookUpdating) return Json("""{"status":"UPDATING"}""");
        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length != 2 || parts[1] != "json") return new HttpResponseMessage(HttpStatusCode.NotFound);
        lock (_gate)
        {
            return _us.TryGetValue(Uri.UnescapeDataString(parts[0]), out var r) ? Json(r.ToJsonString()) : Json("""{"status":"INVALID"}""");
        }
    }

    private async Task<HttpResponseMessage> HamQthAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (HamQthStatus is { } status) return Problem(status, "Service unavailable");
        var path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Post && path == "/api/v2/login")
        {
            if (HamQthLoginPausedFor is { } wait)
            {
                var r = Problem(HttpStatusCode.TooManyRequests, "Too many wrong passwords.");
                r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(wait);
                return r;
            }
            var body = await request.Content!.ReadAsStringAsync(ct).ConfigureAwait(false);
            var login = JsonNode.Parse(body)!.AsObject();
            if (login["callsign"]?.GetValue<string>() != HamQthLogin.User || login["password"]?.GetValue<string>() != HamQthLogin.Password)
                return Problem(HttpStatusCode.Unauthorized, "Wrong callsign or password.");
            lock (_gate)
            {
                HamQthLogins++;
                var token = "tok" + ++_nextToken;
                _tokens.Add(token);
                return Json(new JsonObject { ["token"] = token, ["expiresIn"] = TokenSeconds }.ToJsonString());
            }
        }
        if (request.Method == HttpMethod.Get && path.StartsWith("/api/v2/callbook/", StringComparison.Ordinal))
        {
            var bearer = request.Headers.Authorization?.Parameter;
            lock (_gate)
            {
                if (bearer is null || (bearer != HamQthKey && !_tokens.Contains(bearer)))
                    return Problem(HttpStatusCode.Unauthorized, "Log in first.");
                var call = Uri.UnescapeDataString(path["/api/v2/callbook/".Length..]);
                if (_hamQth.TryGetValue(call, out var r)) return Json(r.ToJsonString());
                // A portable call finds the home record when it has none of its own.
                var home = call.Split('/').OrderByDescending(p => p.Length).First();
                return _hamQth.TryGetValue(home, out var h) ? Json(h.ToJsonString()) : Problem(HttpStatusCode.NotFound, $"Callsign {call} not found.");
            }
        }
        return Problem(HttpStatusCode.NotFound, "No such endpoint.");
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Problem(HttpStatusCode status, string detail) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { title = status.ToString(), status = (int)status, detail }), Encoding.UTF8,
            "application/problem+json"),
    };

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing) _fallback?.Dispose();
        base.Dispose(disposing);
    }
}
