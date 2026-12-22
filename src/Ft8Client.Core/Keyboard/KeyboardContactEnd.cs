// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.Core.Contacts;

namespace Ft8Client.Core.Keyboard;

/// <summary>How a PSK or RTTY contact ended, for the usage counts. Holds no call, text or frequency.</summary>
/// <param name="Flow">Whether I answered their CQ or they answered mine.</param>
/// <param name="TailEnder">True when they called me just after my last contact, with no CQ of mine out.</param>
/// <param name="Outcome">Logged, abandoned or stopped by the watchdog.</param>
/// <param name="Sent">True when at least one of my overs finished going out in this contact (an over cut short does not count).</param>
/// <param name="Replaced">True when a new contact or a CQ took its place before it finished.</param>
public sealed record KeyboardContactEnd(ContactFlow Flow, bool TailEnder, ContactOutcome Outcome, bool Sent, bool Replaced);
