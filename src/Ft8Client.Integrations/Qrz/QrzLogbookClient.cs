// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using Ft8Client.Data.Adif;

namespace Ft8Client.Integrations.Qrz;

/// <summary>
/// QRZ Logbook API client (https://www.qrz.com/docs/logbook/QRZLogbookAPI.html). POST form-encoded to
/// <c>https://logbook.qrz.com/api</c>; every request carries KEY and ACTION. Never sends <c>OPTION=REPLACE</c>.
/// </summary>
public sealed class QrzLogbookClient(HttpClient http, Uri? endpoint = null)
{
    /// <summary>The production endpoint.</summary>
    public static readonly Uri DefaultEndpoint = new("https://logbook.qrz.com/api");

    /// <summary>Records per FETCH page.</summary>
    public const int PageSize = 250;

    private readonly Uri _endpoint = endpoint ?? DefaultEndpoint;

    /// <summary>STATUS: checks the key and returns the logbook totals.</summary>
    public async Task<QrzStatus> StatusAsync(string key, CancellationToken ct)
    {
        var r = await SendAsync(key, "STATUS", [], ct).ConfigureAwait(false);
        ThrowIfFailed(r);
        return new QrzStatus(r["CALLSIGN"] ?? r["OWNER"], r["BOOK_NAME"], Int(r["COUNT"]), Int(r["CONFIRMED"]), Int(r["DXCC_COUNT"]));
    }

    /// <summary>One FETCH page. An empty page (<c>RESULT=FAIL&amp;COUNT=0</c>) returns no records.</summary>
    /// <param name="key">Logbook key.</param>
    /// <param name="afterLogId">Return records with a log id at or above this.</param>
    /// <param name="modifiedSince">Only records modified since this date, for incremental sync.</param>
    /// <param name="ct">Cancellation.</param>
    public async Task<IReadOnlyList<AdifRecord>> FetchPageAsync(string key, long afterLogId, DateTime? modifiedSince, CancellationToken ct)
    {
        var option = $"MAX:{PageSize},AFTERLOGID:{afterLogId.ToString(CultureInfo.InvariantCulture)}";
        if (modifiedSince is { } since) option = string.Create(CultureInfo.InvariantCulture, $"MODSINCE:{since:yyyy-MM-dd},") + option;
        var r = await SendAsync(key, "FETCH", [new("OPTION", option)], ct).ConfigureAwait(false);
        if (r.Result.Equals("FAIL", StringComparison.OrdinalIgnoreCase) && (r.Count ?? 0) == 0 && r.Reason is null) return [];
        ThrowIfFailed(r);
        return r.Adif is null ? [] : AdifReader.Read(r.Adif);
    }

    /// <summary>INSERT one record. Duplicates count as uploaded; nothing is ever replaced.</summary>
    public async Task<QrzInsertResult> InsertAsync(string key, AdifRecord record, CancellationToken ct)
    {
        QrzResponse r;
        try
        {
            r = await SendAsync(key, "INSERT", [new("ADIF", AdifWriter.Record(record))], ct).ConfigureAwait(false);
        }
        catch (QrzException ex) when (ex.IsAuth)
        {
            return new QrzInsertResult(QrzInsertOutcome.AuthFailed, null, ex.Message, ex.NeedsSubscription);
        }
        catch (QrzException ex)
        {
            return new QrzInsertResult(QrzInsertOutcome.Transient, null, ex.Message);
        }

        switch (r.Result.ToUpperInvariant())
        {
            case "OK":
                return new QrzInsertResult(QrzInsertOutcome.Inserted, long.TryParse(r["LOGID"], out var id) ? id : null, null);
            case "AUTH":
                return new QrzInsertResult(QrzInsertOutcome.AuthFailed, null, CleanReason(r.Reason) ?? "The QRZ key lacks logbook privileges.");
            case "REPLACE":
                return new QrzInsertResult(QrzInsertOutcome.Duplicate, long.TryParse(r["LOGID"], out var rid) ? rid : null, r.Reason);
            default:
                var reason = r.Reason ?? "QRZ refused the contact.";
                return IsDuplicateReason(reason)
                    ? new QrzInsertResult(QrzInsertOutcome.Duplicate, null, reason)
                    : new QrzInsertResult(QrzInsertOutcome.Rejected, null, reason);
        }
    }

    /// <summary>True when QRZ's reason says the contact is already in the log.</summary>
    public static bool IsDuplicateReason(string reason) => reason.Contains("duplicate", StringComparison.OrdinalIgnoreCase);

    private async Task<QrzResponse> SendAsync(string key, string action, List<KeyValuePair<string, string>> extra, CancellationToken ct)
    {
        var form = new List<KeyValuePair<string, string>> { new("KEY", key), new("ACTION", action) };
        form.AddRange(extra);
        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var resp = await http.PostAsync(_endpoint, content, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode ? QrzResponse.Parse(body) : ErrorReply((int)resp.StatusCode, body);
        }
        catch (HttpRequestException ex)
        {
            throw new QrzException($"QRZ is unreachable: {ex.Message}", inner: ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new QrzException("QRZ did not answer in time.", inner: ex);
        }
    }

    /// <summary>
    /// A reply with an HTTP error code. QRZ sends its usual RESULT/REASON body with these too (a bad key gets HTTP 401 and
    /// RESULT=AUTH), so the body is read rather than thrown away. 401 and 403 mean QRZ refused the key: a 403 comes for a
    /// key QRZ knows but will not serve, most likely an account without the paid subscription QRZ's logbook API needs.
    /// Any other code with a QRZ answer in the body is read as usual; without one it is a transient failure.
    /// </summary>
    private static QrzResponse ErrorReply(int code, string body)
    {
        var r = QrzResponse.Parse(body);
        var reason = CleanReason(r.Reason);
        if (code is 401 or 403)
            throw new QrzException(reason ?? $"QRZ answered HTTP {code}", isAuth: true, needsSubscription: code == 403);
        if (r.Result.Length > 0) return r;
        throw new QrzException($"QRZ answered HTTP {code}.");
    }

    /// <summary>
    /// QRZ's REASON, without the report wrapped around it in some replies
    /// (<c>API USER:  BOOK:  STATUS: AUTH REASON: invalid api key EXTENDED: </c> gives <c>invalid api key</c>). Null when empty.
    /// </summary>
    public static string? CleanReason(string? reason)
    {
        if (reason is null) return null;
        var at = reason.IndexOf("REASON:", StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            reason = reason[(at + "REASON:".Length)..];
            var end = reason.IndexOf("EXTENDED:", StringComparison.OrdinalIgnoreCase);
            if (end >= 0) reason = reason[..end];
        }
        reason = reason.Trim();
        return reason.Length == 0 ? null : reason;
    }

    private static void ThrowIfFailed(QrzResponse r)
    {
        if (r.Result.Equals("OK", StringComparison.OrdinalIgnoreCase)) return;
        if (r.Result.Equals("AUTH", StringComparison.OrdinalIgnoreCase))
            throw new QrzException(CleanReason(r.Reason) ?? "The QRZ logbook key was refused.", isAuth: true);
        throw new QrzException(r.Reason ?? $"QRZ answered {r.Result}.");
    }

    private static int Int(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
