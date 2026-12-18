// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Integrations.Qrz;

namespace Ft8Client.Integrations.Lookup;

/// <summary>A callsign database Costas can ask: QRZ XML, HamQTH or callook.info.</summary>
public interface ICallsignSource
{
    /// <summary>True when this source can look <paramref name="call"/> up at all (callook.info only knows US calls).</summary>
    bool CanLookUp(string call);

    /// <summary>
    /// Looks up a call. Returns null only when the service says the call is not in its database. Anything else (the
    /// service down, a timeout, a refused login) throws <see cref="CallsignLookupException"/>, so it is never cached as a miss.
    /// </summary>
    Task<QrzLookupResult?> LookupAsync(string call, CancellationToken ct);
}
