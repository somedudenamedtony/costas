// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Ft2;
using Ft8Client.Core.Keyboard;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Time;
using Ft8Client.Modems.Rtty;

namespace Ft8Client.App.Engine;

/// <summary>Operating configuration of a session, taken from settings.</summary>
public sealed record SessionConfig
{
    /// <summary>How FT8, FT4 and FT2 go out split: <see cref="Ft8Client.Data.Settings.SplitOperations"/> None, Rig or Fake It.</summary>
    public string SplitOperation { get; init; } = Ft8Client.Data.Settings.SplitOperations.None;

    /// <summary>My call.</summary>
    public string MyCall { get; init; } = string.Empty;

    /// <summary>My grid.</summary>
    public string MyGrid { get; init; } = string.Empty;

    /// <summary>Band.</summary>
    public string Band { get; init; } = "20m";

    /// <summary>Mode.</summary>
    public Mode Mode { get; init; } = Mode.Ft8;

    /// <summary>Ranking settings.</summary>
    public RankingSettings Ranking { get; init; } = new();

    /// <summary>Contact settings.</summary>
    public ContactSettings Contact { get; init; } = new();

    /// <summary>When the contest log in use started (see <see cref="ContactSettings.Contest"/>).</summary>
    public DateTime ContestSinceUtc { get; init; }

    /// <summary>Parity for CQ.</summary>
    public SlotParity CqParity { get; init; } = SlotParity.Even;

    /// <summary>Fixed transmit offset, or null for automatic.</summary>
    public int? FixedTxOffsetHz { get; init; }

    /// <summary>Clock offset above which transmit is blocked.</summary>
    public double ClockBlockSeconds { get; init; } = 2.0;

    /// <summary>Latest start after the slot's Tx start.</summary>
    public TimeSpan LateStartLimit { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Latest start after the slot's Tx start for a transmission the operator has just asked for (calling a station or
    /// CQ). Past the late-start limit the part of the message already past is left out; measured with ft8sim and jt9, up
    /// to 4.5 s missing still decodes down to about -15 dB and 5 s missing down to about -5 dB, with a fair chance at
    /// -10 to -15 dB; 6 s missing never decodes. Set by the operator (<c>Operating.CommandStartLimitMs</c>, 0 to 5 s,
    /// default 5 s).
    /// </summary>
    public TimeSpan CommandStartLimit { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>The most an FT4 click may start late: its message is 5.04 s long, so later leaves too little of it.</summary>
    public static readonly TimeSpan Ft4CommandStartCap = TimeSpan.FromSeconds(3);

    /// <summary>
    /// <see cref="CommandStartLimit"/> for a mode. FT4 is held to <see cref="Ft4CommandStartCap"/>, the fixed limit it
    /// had before the setting existed, since a 5 s late start would leave nothing of its message; FT2 to
    /// <see cref="Ft2Timing.CommandStartCap"/>.
    /// </summary>
    public TimeSpan CommandStartLimitFor(Mode mode) => ModeInfo.Slotted(mode) switch
    {
        Mode.Ft4 => Min(CommandStartLimit, Ft4CommandStartCap),
        Mode.Ft2 => Min(CommandStartLimit, Ft2Timing.CommandStartCap),
        _ => CommandStartLimit,
    };

    /// <summary>
    /// <see cref="LateStartLimit"/> for a mode: FT2 never more than <see cref="Ft2Timing.LateStartCap"/>, so a whole
    /// message sent late still ends inside its 3.75 s slot.
    /// </summary>
    public TimeSpan LateStartLimitFor(Mode mode) => mode == Mode.Ft2 ? Min(LateStartLimit, Ft2Timing.LateStartCap) : LateStartLimit;

    /// <summary>
    /// How late after its Tx start an automatic transmission (a reply, the next CQ) may still start in the current
    /// slot. FT8 and FT4: <see cref="LateStartLimit"/>, the whole message shifted later. FT2's slot is too short to
    /// shift a message far, and its decodes land close to the next Tx start, so a late FT2 reply keeps its place in the
    /// slot with its start left out, up to <see cref="Ft2Timing.CommandStartCap"/>, rather than waiting a whole cycle.
    /// </summary>
    public TimeSpan AutoStartLimitFor(Mode mode) => mode == Mode.Ft2 ? Ft2Timing.CommandStartCap : LateStartLimit;

    /// <summary>
    /// True when a late start in <paramref name="mode"/> keeps the message's place in the slot and leaves out the part
    /// already past, rather than shifting the whole message later: a command past the late-start limit in any mode,
    /// and in FT2 an automatic transmission past it too.
    /// </summary>
    public static bool AlignsLateStart(Mode mode, bool command) => command || mode == Mode.Ft2;

    /// <summary>
    /// <see cref="ClockBlockSeconds"/> for a mode: FT2 never more than <see cref="Ft2Timing.ClockBlockSeconds"/>, since
    /// its decoders search only about half a second either side of the usual start.
    /// </summary>
    public double ClockBlockSecondsFor(Mode mode) =>
        mode == Mode.Ft2 ? Math.Min(ClockBlockSeconds, Ft2Timing.ClockBlockSeconds) : ClockBlockSeconds;

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    /// <summary>PTT lead.</summary>
    public TimeSpan PttLead { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Transmit power in watts, for the log.</summary>
    public int PowerWatts { get; init; } = 25;

    /// <summary>My first name, for PSK and RTTY macros.</summary>
    public string MyName { get; init; } = string.Empty;

    /// <summary>Where I am, in words, for PSK and RTTY macros.</summary>
    public string MyQth { get; init; } = string.Empty;

    /// <summary>My radio, for PSK and RTTY macros.</summary>
    public string MyRig { get; init; } = string.Empty;

    /// <summary>My antenna, for PSK and RTTY macros.</summary>
    public string MyAntenna { get; init; } = string.Empty;

    /// <summary>The PSK and RTTY macros.</summary>
    public IReadOnlyList<Macro> Macros { get; init; } = Macro.Defaults;

    /// <summary>RTTY's own macros, or null when RTTY uses <see cref="Macros"/> like PSK.</summary>
    public IReadOnlyList<Macro>? RttyMacros { get; init; }

    /// <summary>The RTTY speed, shift and polarity to send.</summary>
    public RttyFormat Rtty { get; init; } = RttyFormat.Standard;

    /// <summary>Calls hidden and never answered on some bands or modes.</summary>
    public Core.Blocking.BlockList Blocked { get; init; } = Core.Blocking.BlockList.Empty;
}
