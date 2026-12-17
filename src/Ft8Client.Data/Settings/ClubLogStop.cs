// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.Data.Settings;

/// <summary>A persistent Club Log refusal or server-mandated cooldown; no credentials are stored here.</summary>
public sealed class ClubLogStop
{
    /// <summary>The station callsign that was refused.</summary>
    public string Callsign { get; set; } = string.Empty;

    /// <summary>When Club Log refused it, UTC.</summary>
    public DateTime StoppedUtc { get; set; }

    /// <summary>Safe diagnostic reason, without credentials.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>For rate limits only: uploads must not resume before this UTC instant.</summary>
    public DateTime? RetryAfterUtc { get; set; }

    /// <summary>True while the stop still covers this callsign.</summary>
    public bool Covers(string callsign) =>
        string.Equals(Callsign.Trim(), callsign.Trim(), StringComparison.OrdinalIgnoreCase);
}
