// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Settings;

/// <summary>
/// Where callsign lookups (name, city, grid of the station you select or work) come from. The HamQTH and QRZ logins are
/// in the secret store.
/// </summary>
public sealed class CallsignLookupOptions
{
    /// <summary>Free: callook.info for US calls, HamQTH for the rest when a HamQTH login is saved. Needs no setup.</summary>
    public const string Free = "free";

    /// <summary>QRZ XML, for accounts with a paid QRZ XML Logbook Data subscription.</summary>
    public const string Qrz = "qrz";

    /// <summary>No lookups.</summary>
    public const string Off = "off";

    /// <summary>
    /// <see cref="Free"/>, <see cref="Qrz"/> or <see cref="Off"/>; null until the operator picks one, and then
    /// <see cref="Effective"/> keeps QRZ for a station that already had a QRZ login saved and uses the free lookup otherwise.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>
    /// The source in use. <paramref name="qrzLoginSaved"/>: a QRZ username and password are in the secret store;
    /// <paramref name="qrzLookupEnabled"/>: the older QRZ lookup switch (<see cref="QrzOptions.LookupEnabled"/>).
    /// </summary>
    public string Effective(bool qrzLoginSaved, bool qrzLookupEnabled) => Source?.Trim().ToLowerInvariant() switch
    {
        Free => Free,
        Qrz => Qrz,
        Off => Off,
        // Not chosen yet (or a hand edit): stations already looking up on QRZ keep it, everyone else gets the free lookup.
        _ => qrzLoginSaved && qrzLookupEnabled ? Qrz : Free,
    };
}
