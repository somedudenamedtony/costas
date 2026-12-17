// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.Integrations.ClubLog;

/// <summary>What one real-time upload came to.</summary>
public enum ClubLogOutcome
{
    /// <summary>Stored, already there, or stored with changes (HTTP 200 or 201).</summary>
    Stored,

    /// <summary>The record was refused as bad (HTTP 422); sending it again cannot help.</summary>
    Rejected,

    /// <summary>Non-retryable refusal or test token: pause until the operator fixes the problem.</summary>
    Stop,

    /// <summary>A network or service fault: try again later.</summary>
    Retry,
}
