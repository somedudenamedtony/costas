// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Serilog;

namespace Ft8Client.App.Services;

/// <summary>
/// Tells whether the last run of Costas on this data folder ended without closing properly: a hard reset, a power cut, a
/// frozen screen that needed the power button, or the process being killed. Costas writes <c>costas.running</c> once it
/// holds the data folder's lock and deletes it when it closes, or when a crash is handled (a crash has its own report and
/// is not a frozen screen). A file still there at start-up means the last run never got that far.
/// </summary>
public sealed class RunMarker
{
    /// <summary>The marker's name in the data folder.</summary>
    public const string FileName = "costas.running";

    private readonly string _path;
    private int _ended;

    private RunMarker(string path, bool lastRunEndedBadly)
    {
        _path = path;
        LastRunEndedBadly = lastRunEndedBadly;
    }

    /// <summary>True when the marker from the last run was still there: that run did not close properly.</summary>
    public bool LastRunEndedBadly { get; }

    /// <summary>
    /// Reads the last run's marker and writes this run's, in <paramref name="root"/>. Call it only while holding the data
    /// folder's lock, so a second copy cannot see the first one's marker. A file that cannot be read or written counts as
    /// a clean last run: the marker only decides whether to offer help, and must never stop Costas starting.
    /// </summary>
    public static RunMarker Start(string root, DateTime nowUtc)
    {
        var path = Path.Combine(root, FileName);
        var badly = false;
        try
        {
            badly = File.Exists(path);
            File.WriteAllText(path, nowUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + " " + Environment.ProcessId + "\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not write {Marker}; Costas cannot tell next time whether it closed properly", path);
        }
        return new RunMarker(path, badly);
    }

    /// <summary>This run is closing properly (or its crash has been handled): deletes the marker. Only the first call acts.</summary>
    public void End()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0) return;
        try
        {
            File.Delete(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not delete {Marker}; the next start may offer to draw with the CPU", _path);
        }
    }
}
