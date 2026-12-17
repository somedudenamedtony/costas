// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Integrations.Qrz;

namespace Ft8Client.Integrations.Lookup;

/// <summary>
/// The free lookup that needs no setup: callook.info for US calls, and HamQTH (free account) for the rest when a HamQTH
/// login is saved. A US call callook.info does not know is tried on HamQTH too. Without a HamQTH login, calls from
/// outside the US are not looked up at all; their country still comes from the country file.
/// </summary>
public sealed class FreeCallsignSource(ICallsignSource callook, ICallsignSource? hamQth) : ICallsignSource
{
    /// <inheritdoc />
    public bool CanLookUp(string call) => callook.CanLookUp(call) || (hamQth?.CanLookUp(call) ?? false);

    /// <inheritdoc />
    public async Task<QrzLookupResult?> LookupAsync(string call, CancellationToken ct)
    {
        var hq = hamQth is not null && hamQth.CanLookUp(call) ? hamQth : null;
        if (callook.CanLookUp(call))
        {
            QrzLookupResult? us;
            try
            {
                us = await callook.LookupAsync(call, ct).ConfigureAwait(false);
            }
            catch (CallsignLookupException) when (hq is not null)
            {
                // callook.info down or updating: HamQTH has most US stations too.
                return await hq.LookupAsync(call, ct).ConfigureAwait(false);
            }
            if (us is not null || hq is null) return us;
        }
        return hq is null ? null : await hq.LookupAsync(call, ct).ConfigureAwait(false);
    }
}
