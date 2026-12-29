// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Localization;

namespace Ft8Client.App.Engine;

/// <summary>
/// Checks the recordings that <c>--simulate</c> (or the developer replay setting) names before Costas replays them. A
/// folder that is missing, unreadable or holds no WAV file used to fall back to the live sound card while the radio was
/// simulated (issue #311): an operator testing without the radio still had the radio's audio open, and an empty folder
/// stopped Costas at start-up. Now Costas replays silence instead and says why.
/// </summary>
public static class ReplayRecordings
{
    /// <summary>Null when <paramref name="path"/> is a WAV file or a folder holding at least one; otherwise why it cannot be replayed.</summary>
    public static string? Problem(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var shown = Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? "." : path);
        try
        {
            if (File.Exists(path)) return null;
            if (!Directory.Exists(path))
                return Loc.F("No recordings to replay: {0} was not found. Costas opened neither the radio nor the sound card.", shown);
            return Directory.EnumerateFiles(path, "*.wav", SearchOption.AllDirectories).Any()
                ? null
                : Loc.F("No recordings to replay: {0} holds no WAV files. Costas opened neither the radio nor the sound card.", shown);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Loc.F("The recordings in {0} could not be read ({1}). Costas opened neither the radio nor the sound card.", shown, ex.Message);
        }
    }
}
