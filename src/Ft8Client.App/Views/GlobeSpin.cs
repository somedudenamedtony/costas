// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.Views;

/// <summary>
/// Decides when the world globe turns on its own. Turning redraws it 20 times a second for as long as it is on screen,
/// which on a computer with built-in graphics and a big screen is a steady load that never ends (issue #311). So it turns
/// as before while someone is using Costas, and rests (stands still, redrawing only when its data changes) once its
/// window is minimized, or nobody has moved the mouse or pressed a key in it for <see cref="RestAfter"/>, which is also
/// what happens while the operator works in another program. Activity in the window starts it turning again.
/// </summary>
public sealed class GlobeSpin
{
    /// <summary>How long after the last mouse or key activity in the window the globe keeps turning.</summary>
    public static readonly TimeSpan RestAfter = TimeSpan.FromMinutes(2);

    /// <summary>The timer step while turning: the globe's look and speed, unchanged.</summary>
    public static readonly TimeSpan TurnInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// The timer step while turning when the windows are drawn with the CPU (Settings › Appearance › Drawing): four
    /// redraws a second instead of twenty, each turning four times as far, so the globe keeps its speed for a fifth of the
    /// drawing work. At 4K a twenty-a-second globe alone kept one CPU core busy (issue #311).
    /// </summary>
    public static readonly TimeSpan CalmTurnInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>Degrees of longitude per step at <see cref="TurnInterval"/>.</summary>
    public const double TurnDegrees = 0.3;

    /// <summary>The timer step while resting: only to notice that it should turn again.</summary>
    public static readonly TimeSpan RestInterval = TimeSpan.FromSeconds(1);

    private DateTime _lastActivityUtc;

    /// <summary>Starts as if the operator had just been active, so a globe that comes into view turns.</summary>
    public GlobeSpin(DateTime nowUtc) => _lastActivityUtc = nowUtc;

    /// <summary>The operator moved the mouse, clicked, scrolled or pressed a key in the window, or brought it to the front.</summary>
    public void Activity(DateTime nowUtc)
    {
        if (nowUtc > _lastActivityUtc) _lastActivityUtc = nowUtc;
    }

    /// <summary>
    /// True when the globe should turn now: it is shown and free to turn (<paramref name="free"/>: on screen, in world
    /// view, not under the pointer and not turned by hand), its window is shown (not minimized), and the operator was
    /// active in it within <see cref="RestAfter"/>.
    /// </summary>
    public bool ShouldTurn(bool free, bool windowShown, DateTime nowUtc) =>
        free && windowShown && nowUtc - _lastActivityUtc < RestAfter;

    /// <summary>The timer step for the state <see cref="ShouldTurn"/> gave.</summary>
    public static TimeSpan IntervalFor(bool turning) => IntervalFor(turning, calm: false);

    /// <summary>The timer step for the state <see cref="ShouldTurn"/> gave; <paramref name="calm"/> when drawing with the CPU.</summary>
    public static TimeSpan IntervalFor(bool turning, bool calm) => !turning ? RestInterval : TurningInterval(calm);

    /// <summary>The timer step while turning: <see cref="CalmTurnInterval"/> when <paramref name="calm"/>, else <see cref="TurnInterval"/>.</summary>
    public static TimeSpan TurningInterval(bool calm) => calm ? CalmTurnInterval : TurnInterval;

    /// <summary>Degrees to turn each step, so the globe turns at the same speed whichever interval is used.</summary>
    public static double StepDegrees(bool calm) => TurnDegrees * TurningInterval(calm).Ticks / TurnInterval.Ticks;
}
