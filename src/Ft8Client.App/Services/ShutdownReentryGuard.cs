// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Serilog;

namespace Ft8Client.App.Services;

/// <summary>
/// Turns away a second request to shut down while Costas is already closing. Closing stops the radio, jt9 and the
/// services from the lifetime's Exit event, and while it waits Windows messages are still handled on the UI thread. A
/// Windows restart, log-off or installer (WM_QUERYENDSESSION), or another Shutdown() posted earlier, then asked the
/// lifetime to shut down again, and Avalonia threw "Application is already shutting down." from inside the window
/// message: an unhandled exception that ended Costas in the middle of its clean stop (Sentry COSTAS-7). Avalonia raises
/// ShutdownRequested before that check, so a request cancelled there is ignored instead. Costas is ending anyway: the
/// operating system waits for it to finish closing rather than cutting it off.
/// </summary>
internal sealed class ShutdownReentryGuard
{
    private int _exiting;

    /// <summary>True once the lifetime's Exit has started: the shutdown is under way and cannot be cancelled.</summary>
    public bool Exiting => Volatile.Read(ref _exiting) != 0;

    /// <summary>
    /// Watches <paramref name="desktop"/>. Call before anything else subscribes to its Exit, so a shutdown request that
    /// arrives while those handlers run is already turned away.
    /// </summary>
    public void Attach(IClassicDesktopStyleApplicationLifetime desktop)
    {
        desktop.Exit += (_, _) => MarkExiting();
        desktop.ShutdownRequested += (_, e) => OnShutdownRequested(e);
    }

    /// <summary>Records that the shutdown has reached the lifetime's Exit.</summary>
    public void MarkExiting() => Volatile.Write(ref _exiting, 1);

    /// <summary>Cancels <paramref name="e"/> when Costas is already closing; otherwise leaves it alone.</summary>
    public void OnShutdownRequested(ShutdownRequestedEventArgs e)
    {
        if (!Exiting) return;
        e.Cancel = true;
        Log.Information("Shutdown requested while Costas is already closing: ignored");
    }
}
