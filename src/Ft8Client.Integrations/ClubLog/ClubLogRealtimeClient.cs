// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ft8Client.Data.Adif;

namespace Ft8Client.Integrations.ClubLog;

/// <summary>Club Log REST v1 uploads, authenticated with the operator's personal bearer token.</summary>
public sealed class ClubLogRealtimeClient
{
    public const string Url = "https://clublog.org/api/v1/qso";
    public const int BatchLimit = 100;

    private readonly HttpClient _http;
    private readonly Uri _url;

    public ClubLogRealtimeClient(HttpClient http, Uri? url = null)
    {
        _http = http;
        _url = url ?? new Uri(Url);
    }

    /// <summary>Uploads a single new contact or a batch of queued contacts. Results correspond to request order.</summary>
    public async Task<IReadOnlyList<ClubLogUploadResult>> UploadAsync(string token, string callsign,
        IReadOnlyList<AdifRecord> records, CancellationToken ct)
    {
        if (records.Count is < 1 or > BatchLimit)
            throw new ArgumentOutOfRangeException(nameof(records));

        var batch = records.Count > 1;
        var entries = records.Select(record => new { call = callsign, adif = AdifWriter.Record(record) }).ToArray();
        using var request = new HttpRequestMessage(HttpMethod.Post, batch ? new Uri(_url.AbsoluteUri.TrimEnd('/') + "/batch") : _url)
        {
            Content = batch ? JsonContent.Create(new { qsos = entries }) : JsonContent.Create(entries[0]),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        IReadOnlyList<ClubLogUploadResult> All(ClubLogUploadResult result) =>
            Enumerable.Repeat(result, records.Count).ToArray();
        try
        {
            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var json = Parse(body);
            var root = json?.RootElement ?? default;
            var error = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var detail) ? detail : root;
            var message = SafeMessage(error, token);
            var code = response.StatusCode;

            if (code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict
                || (int)code == 444)
                return All(new(ClubLogOutcome.Stop, $"Club Log refused the request ({(int)code}): {message}"));

            if (code == HttpStatusCode.TooManyRequests)
            {
                var header = response.Headers.RetryAfter;
                TimeSpan? wait = header?.Delta;
                if (wait is null && header?.Date is { } date) wait = date - DateTimeOffset.UtcNow;
                if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("details", out var details)
                    && details.ValueKind == JsonValueKind.Object && details.TryGetProperty("retry_after", out var seconds)
                    && seconds.ValueKind == JsonValueKind.Number && seconds.TryGetInt32(out var n) && n >= 0)
                    wait = TimeSpan.FromSeconds(Math.Max(n, wait?.TotalSeconds ?? 0));
                return All(new(ClubLogOutcome.Retry, "Club Log rate limit; waiting to retry", RetryAfter: wait is { } w && w > TimeSpan.Zero ? w : TimeSpan.FromMinutes(1)));
            }

            if (code == HttpStatusCode.UnprocessableEntity)
                return All(new(batch ? ClubLogOutcome.Stop : ClubLogOutcome.Rejected, $"Club Log rejected the request: {message}"));

            if (code is not (HttpStatusCode.OK or HttpStatusCode.Created))
                return All(new(ClubLogOutcome.Retry, $"Club Log answered {(int)code}; waiting to retry"));

            if (!batch || IsTestMode(root)) return All(ReadResult(root, token));

            // Never acknowledge a partial/malformed batch response: the server may have accepted it already.
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("results", out var results)
                || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() != records.Count)
                return All(new(ClubLogOutcome.Retry, "Club Log returned an unexpected batch response; waiting to retry"));
            var parsed = results.EnumerateArray().Select(result => ReadResult(result, token)).ToArray();
            var stop = parsed.FirstOrDefault(result => result.Outcome == ClubLogOutcome.Stop);
            if (stop is not null) return All(stop);
            return parsed.Any(result => result.Outcome == ClubLogOutcome.Retry)
                ? All(new(ClubLogOutcome.Retry, "Club Log returned an unexpected batch response; waiting to retry"))
                : parsed;
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            return All(new(ClubLogOutcome.Retry, "Club Log could not be reached; waiting to retry"));
        }
    }

    private static bool IsTestMode(JsonElement result) =>
        result.ValueKind == JsonValueKind.Object && result.TryGetProperty("test_mode", out var test) && test.ValueKind == JsonValueKind.True;

    private static ClubLogUploadResult ReadResult(JsonElement result, string token)
    {
        var message = SafeMessage(result, token);
        var status = Text(result, "status");
        if (IsTestMode(result))
            return new(ClubLogOutcome.Stop, "Club Log test token validated the request but stored nothing. Create a normal token to upload contacts.");
        if (status == "rejected" || message.Contains("dropped", StringComparison.OrdinalIgnoreCase))
            return new(ClubLogOutcome.Rejected, $"Club Log rejected the contact: {message}");
        if ((status is "created" or "duplicate" or "updated")
            && result.TryGetProperty("qsoid", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var qsoId) && qsoId > 0)
            return new(ClubLogOutcome.Stored, message, qsoId);
        return new(ClubLogOutcome.Retry, "Club Log did not confirm that the contact was stored; waiting to retry");
    }

    private static JsonDocument? Parse(string body)
    {
        try { return JsonDocument.Parse(body); }
        catch (JsonException) { return null; }
    }

    private static string? Text(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;

    // Never include a raw response or authentication credential in diagnostics.
    private static string SafeMessage(JsonElement result, string token)
    {
        var message = (Text(result, "message") ?? "No details").Replace(token, "[redacted]", StringComparison.Ordinal)
            .ReplaceLineEndings(" ").Trim();
        return message.Length > 160 ? message[..160] + "…" : message;
    }
}
