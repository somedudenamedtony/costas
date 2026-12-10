// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Rig.Flex;

/// <summary>
/// When to ask the radio again for its amplifiers' status (<c>sub amplifier all</c>, which makes it send each device's
/// full status again). A PowerGenius XL was reported as FAULT at start-up while it sat in standby, and showed right
/// only after it was switched (Costas 0.1.1020, FLEX-8600 on Linux): the radio may pass on a state from the amp's
/// start-up and not the one that followed. So while any amplifier reports FAULT, starting, self-check or no state Costas
/// knows, it asks again after <see cref="DefaultFirst"/>, doubling up to <see cref="DefaultLongest"/>, at most
/// <see cref="Limit"/> times; a settled state (standby, operate, transmitting) ends the episode and resets the count.
/// Asking again only subscribes: it never switches anything.
/// </summary>
public sealed class FlexRecheck
{
    /// <summary>The wait before the first ask, from when the unsettled state was first seen.</summary>
    public static readonly TimeSpan DefaultFirst = TimeSpan.FromSeconds(5);

    /// <summary>The longest wait between asks.</summary>
    public static readonly TimeSpan DefaultLongest = TimeSpan.FromMinutes(1);

    /// <summary>The most asks in one episode (about three minutes with the defaults).</summary>
    public const int Limit = 6;

    private readonly TimeSpan _first;
    private readonly TimeSpan _longest;
    private DateTime? _due;
    private TimeSpan _gap;
    private int _asked;

    /// <summary>Creates the schedule; <paramref name="first"/> and <paramref name="longest"/> are shortened in tests.</summary>
    public FlexRecheck(TimeSpan? first = null, TimeSpan? longest = null)
    {
        _first = first ?? DefaultFirst;
        _longest = longest ?? DefaultLongest;
        if (_longest < _first) _longest = _first;
    }

    /// <summary>How many times the radio has been asked again in this episode.</summary>
    public int Asked => _asked;

    /// <summary>
    /// True when any amplifier reports a state that may be stale or not settled: FAULT, POWERUP, SELFCHECK, no state yet
    /// or one Costas does not know. A tuner never counts.
    /// </summary>
    public static bool Unsettled(FlexAccessories a) =>
        a.Amplifiers.Any(x => x.State is FlexAmpState.Fault or FlexAmpState.Unknown or FlexAmpState.PowerUp or FlexAmpState.SelfCheck);

    /// <summary>
    /// Looks at what is known <paramref name="now"/> and says whether to ask the radio again now. Call it regularly
    /// (Costas calls it after each ping); each true answer counts as one ask.
    /// </summary>
    public bool Due(FlexAccessories known, DateTime now)
    {
        if (!Unsettled(known))
        {
            _due = null;
            _asked = 0;
            return false;
        }
        if (_due is not { } due)
        {
            _gap = _first;
            _due = now + _first;
            return false;
        }
        if (now < due || _asked >= Limit) return false;
        _asked++;
        _gap = _gap + _gap > _longest ? _longest : _gap + _gap;
        _due = now + _gap;
        return true;
    }
}
