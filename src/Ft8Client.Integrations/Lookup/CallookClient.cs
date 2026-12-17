// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using System.Text.Json;
using Ft8Client.Core.Messages;
using Ft8Client.Integrations.Qrz;

namespace Ft8Client.Integrations.Lookup;

/// <summary>
/// callook.info (https://callook.info/api_reference.php): free US callsign data from the FCC's daily database, no account
/// and no key ("publicly available and free to use however you wish"). Only US calls; others are never sent.
/// </summary>
public sealed class CallookClient(HttpClient http, Uri? endpoint = null) : ICallsignSource
{
    /// <summary>The production endpoint.</summary>
    public static readonly Uri DefaultEndpoint = new("https://callook.info/");

    private readonly Uri _endpoint = endpoint ?? DefaultEndpoint;

    /// <inheritdoc />
    public bool CanLookUp(string call) => UsCallsign.IsFcc(call);

    /// <inheritdoc />
    public async Task<QrzLookupResult?> LookupAsync(string call, CancellationToken ct)
    {
        var c = Callsign.BaseCall(call);
        if (!UsCallsign.IsFcc(c)) return null;
        JsonDocument doc;
        try
        {
            using var resp = await http.GetAsync(new Uri(_endpoint, Uri.EscapeDataString(c) + "/json"), ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) throw new CallsignLookupException($"callook.info answered HTTP {(int)resp.StatusCode}.");
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            doc = JsonDocument.Parse(body);
        }
        catch (HttpRequestException ex)
        {
            throw new CallsignLookupException($"callook.info is unreachable: {ex.Message}", inner: ex);
        }
        catch (JsonException ex)
        {
            throw new CallsignLookupException("callook.info returned unreadable data.", inner: ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new CallsignLookupException("callook.info did not answer in time.", inner: ex);
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new CallsignLookupException("callook.info returned unreadable data.");
            var status = Str(root, "status")?.ToUpperInvariant();
            switch (status)
            {
                case "VALID":
                    break;
                case "INVALID":
                    return null;
                case "UPDATING":
                    // Offline for a few minutes each day while it loads the FCC's new data: not a miss.
                    throw new CallsignLookupException("callook.info is updating its database.");
                default:
                    throw new CallsignLookupException("callook.info returned unreadable data.");
            }
            // An old call of someone who has a new one answers with the new call's licence: that is not this station.
            var current = Str(Obj(root, "current"), "callsign");
            if (current is not null && !string.Equals(current, c, StringComparison.OrdinalIgnoreCase)) return null;
            return Map(root, c);
        }
    }

    private static QrzLookupResult Map(JsonElement root, string call)
    {
        var type = Str(root, "type")?.ToUpperInvariant();
        var (city, state) = CityState(Str(Obj(root, "address"), "line2"));
        var location = Obj(root, "location");
        return new QrzLookupResult
        {
            Call = call,
            Name = type == "PERSON" ? PersonName(Str(root, "name")) : Str(root, "name"),
            City = city,
            State = state,
            Grid = Str(location, "gridsquare"),
            Lat = Num(location, "latitude"),
            Lon = Num(location, "longitude"),
            LicenseClass = ClassLetter(Str(Obj(root, "current"), "operClass")),
        };
    }

    /// <summary>The FCC's <c>LAST, FIRST M</c> in capitals as <c>First M Last</c>.</summary>
    internal static string? PersonName(string? fcc)
    {
        if (string.IsNullOrWhiteSpace(fcc)) return null;
        var parts = fcc.Split(',', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var ordered = parts.Length == 2 ? $"{parts[1]} {parts[0]}" : parts[0];
        return Title(ordered);
    }

    // Capitals as the FCC keeps them, to Title Case: a letter after a space, hyphen or apostrophe starts a word (O'Brien).
    private static string Title(string text)
    {
        var chars = text.ToLowerInvariant().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (i == 0 || chars[i - 1] is ' ' or '-' or '\'') chars[i] = char.ToUpperInvariant(chars[i]);
        }
        return new string(chars);
    }

    /// <summary>The city and state from the FCC address's second line, <c>NEWINGTON, CT 06111</c>.</summary>
    internal static (string? City, string? State) CityState(string? line2)
    {
        if (string.IsNullOrWhiteSpace(line2)) return (null, null);
        var comma = line2.LastIndexOf(',');
        if (comma < 0) return (null, null);
        var city = line2[..comma].Trim();
        var rest = line2[(comma + 1)..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var state = rest.Length > 0 && rest[0].Length == 2 && rest[0].All(char.IsLetter) ? rest[0].ToUpperInvariant() : null;
        return (city.Length == 0 ? null : Title(city), state);
    }

    // callook spells the class out; the station details show QRZ's letters (E, A, G, T, N).
    private static string? ClassLetter(string? cls) => cls?.Trim().ToUpperInvariant() switch
    {
        "EXTRA" => "E",
        "ADVANCED" => "A",
        "GENERAL" => "G",
        "TECHNICIAN" or "TECHNICIAN PLUS" => "T",
        "NOVICE" => "N",
        null or "" => null,
        var other => other,
    };

    private static JsonElement? Obj(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static string? Str(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            && v.GetString()?.Trim() is { Length: > 0 } s ? s : null;

    private static double? Num(JsonElement? e, string name) =>
        double.TryParse(Str(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
}
