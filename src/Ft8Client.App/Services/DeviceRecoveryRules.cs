// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Diagnostics.CodeAnalysis;

namespace Ft8Client.App.Services;

/// <summary>
/// When the device recovery pass reopens an audio device that went away (typically a radio switched off with its USB
/// audio). Kept apart from <see cref="AppHost"/> so the rules, the transmit one above all, have tests.
/// </summary>
internal static class DeviceRecoveryRules
{
    /// <summary>
    /// True when the saved input should be opened again now: it is the device in use (Station setup switches to a new one
    /// itself), it is closed or has stopped, the last failed try is long enough ago, and the system lists it again. The
    /// list is read last, and only when everything else says yes.
    /// </summary>
    public static bool ReopenInput([NotNullWhen(true)] string? savedId, string? inUseId, bool open, bool stopped, DateTime nowUtc, DateTime retryAtUtc,
        Func<IEnumerable<string>> listedIds)
    {
        if (savedId is null || !string.Equals(savedId, inUseId, StringComparison.Ordinal)) return false;
        if ((open && !stopped) || nowUtc < retryAtUtc) return false;
        return listedIds().Any(id => string.Equals(id, savedId, StringComparison.Ordinal));
    }

    /// <summary>
    /// True when the saved output should be opened again now. As for the input, and never while a transmission is on: a
    /// fault mid-transmission has halted it, and the swap waits until PTT is down so a fresh device never starts playing
    /// into a keyed radio.
    /// </summary>
    public static bool ReopenOutput([NotNullWhen(true)] string? savedId, string? inUseId, bool open, bool faulted, bool transmitting, DateTime nowUtc,
        DateTime retryAtUtc, Func<IEnumerable<string>> listedIds)
    {
        if (savedId is null || !string.Equals(savedId, inUseId, StringComparison.Ordinal)) return false;
        if ((open && !faulted) || nowUtc < retryAtUtc) return false;
        if (transmitting) return false;
        return listedIds().Any(id => string.Equals(id, savedId, StringComparison.Ordinal));
    }
}
