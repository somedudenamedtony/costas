// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Settings;

namespace Ft8Client.App.Services;

/// <summary>
/// Whether the windows are drawn with the CPU instead of the graphics card. Linux only (X11's software renderer): the
/// Settings › Appearance choice, or <c>--draw-with-cpu</c> for a computer where Costas freezes the screen before Settings
/// can be opened. Windows and macOS always use the graphics card.
/// </summary>
public static class DrawingChoice
{
    /// <summary>
    /// True when this run draws with the CPU: set once by the program as it starts, before any window opens, and read by
    /// controls that redraw on a timer (the spinning globe) to redraw less often.
    /// </summary>
    public static bool CpuInUse { get; internal set; }

    /// <summary>True to draw with the CPU.</summary>
    public static bool UseCpu(CommandLine args, AppearanceOptions appearance, bool linux)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(appearance);
        return linux && (args.DrawWithCpu || appearance.DrawWithCpu);
    }

    /// <summary>
    /// True to offer drawing with the CPU at start-up: on Linux, when the last run did not close properly (a frozen screen
    /// often ends in the power button) and the windows are not drawn with the CPU already.
    /// </summary>
    public static bool Offer(bool linux, bool lastRunEndedBadly, bool drawingWithCpu) => linux && lastRunEndedBadly && !drawingWithCpu;
}
