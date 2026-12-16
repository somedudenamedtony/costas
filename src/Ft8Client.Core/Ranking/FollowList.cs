// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Messages;

namespace Ft8Client.Core.Ranking;

/// <summary>
/// The stations the operator follows this session (issue #259): pinned at the top of the call list in the order they
/// were followed, kept listed while they are quiet, and never called on their own. Following transmits nothing.
/// </summary>
public sealed class FollowList
{
    /// <summary>The most stations that can be followed at once, so the pinned rows never crowd out the list.</summary>
    public const int Max = 8;

    private readonly List<string> _calls = [];

    /// <summary>Followed calls, normalised, in the order they were followed.</summary>
    public IReadOnlyList<string> Calls => _calls;

    /// <summary>Number of followed stations.</summary>
    public int Count => _calls.Count;

    /// <summary>True when no more stations can be followed.</summary>
    public bool IsFull => _calls.Count >= Max;

    /// <summary>True when the call is followed.</summary>
    public bool Contains(string? call) => call is not null && _calls.Exists(c => Callsign.EqualsCall(c, call));

    /// <summary>
    /// Follows a station. A call already followed keeps its place. Refused (false) for an empty or unresolved
    /// (<c>&lt;...&gt;</c>) call, and when <see cref="Max"/> stations are already followed.
    /// </summary>
    /// <param name="call">The station's call.</param>
    public bool Add(string? call)
    {
        if (string.IsNullOrWhiteSpace(call)) return false;
        var c = Callsign.Normalize(call);
        if (c.StartsWith('<')) return false;
        if (Contains(c)) return true;
        if (IsFull) return false;
        _calls.Add(c);
        return true;
    }

    /// <summary>Stops following a station. False when it was not followed.</summary>
    /// <param name="call">The station's call.</param>
    public bool Remove(string? call) => call is not null && _calls.RemoveAll(c => Callsign.EqualsCall(c, call)) > 0;

    /// <summary>Stops following every station whose call matches (a call put on the block list).</summary>
    /// <param name="match">Which calls to drop.</param>
    public void RemoveWhere(Func<string, bool> match)
    {
        ArgumentNullException.ThrowIfNull(match);
        _calls.RemoveAll(c => match(c));
    }

    /// <summary>Stops following everyone (band or mode change).</summary>
    public void Clear() => _calls.Clear();
}
