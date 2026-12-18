// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Integrations.Lookup;

/// <summary>
/// A callsign lookup failed for a reason other than "not found", so nothing is cached and the call is asked about again
/// later. <see cref="IsAuth"/> is set when the service refused the login or key, and <see cref="NeedsSubscription"/>
/// when QRZ accepted the login but the account has no QRZ XML subscription.
/// </summary>
public class CallsignLookupException(string message, bool isAuth = false, Exception? inner = null, bool needsSubscription = false)
    : Exception(message, inner)
{
    /// <summary>The login, password or key was refused (or the service paused logins after wrong passwords).</summary>
    public bool IsAuth { get; } = isAuth;

    /// <summary>The QRZ account has no XML subscription, which QRZ lookups need.</summary>
    public bool NeedsSubscription { get; } = needsSubscription;
}
