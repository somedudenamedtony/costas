// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// Finds WSJT-X's settings files and data folders. WSJT-X keeps its settings in Qt's configuration folder and its log
/// and <c>ALL.TXT</c> in Qt's application data folder: on Windows both are <c>%LOCALAPPDATA%</c>
/// (<c>WSJT-X.ini</c> and <c>WSJT-X\</c>); on Linux <c>~/.config/WSJT-X.ini</c> and <c>~/.local/share/WSJT-X/</c>.
/// A copy started with <c>--rig-name X</c> uses <c>WSJT-X - X</c> for both (docs/08-open-questions.md).
/// Nothing here writes to WSJT-X's files.
/// </summary>
public static class WsjtxLocator
{
    /// <summary>WSJT-X's application name.</summary>
    public const string AppName = "WSJT-X";

    /// <summary>The log WSJT-X writes in its data folder.</summary>
    public const string LogFileName = "wsjtx_log.adi";

    /// <summary>The folder WSJT-X's settings file is in on this computer.</summary>
    public static string DefaultSettingsRoot() =>
        OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c
                ? c
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

    /// <summary>The folder WSJT-X's data folders are in on this computer.</summary>
    public static string DefaultDataRoot() =>
        OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d
                ? d
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");

    /// <summary>Every WSJT-X set-up on this computer (see <see cref="Find(string, string)"/>).</summary>
    public static IReadOnlyList<WsjtxInstall> Find() => Find(DefaultSettingsRoot(), DefaultDataRoot());

    /// <summary>
    /// Every WSJT-X set-up with a settings file in <paramref name="settingsRoot"/> or a data folder in
    /// <paramref name="dataRoot"/>, plain WSJT-X first, then by rig name. A folder that cannot be read counts as empty.
    /// </summary>
    public static IReadOnlyList<WsjtxInstall> Find(string settingsRoot, string dataRoot)
    {
        var names = new Dictionary<string, (string? Ini, string? Data)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in List(() => Directory.GetFiles(settingsRoot, AppName + "*.ini")))
        {
            var name = Path.GetFileNameWithoutExtension(f);
            if (IsAppName(name)) names[name] = (f, null);
        }
        foreach (var d in List(() => Directory.GetDirectories(dataRoot, AppName + "*")))
        {
            var name = Path.GetFileName(d);
            if (!IsAppName(name)) continue;
            names[name] = (names.GetValueOrDefault(name).Ini, d);
        }
        return names
            .Select(kv => new WsjtxInstall(kv.Key, kv.Value.Ini, kv.Value.Data))
            .OrderBy(i => i.RigName is not null)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>True for <c>WSJT-X</c> and <c>WSJT-X - &lt;rig name&gt;</c>, the only names WSJT-X gives its files.</summary>
    public static bool IsAppName(string name) =>
        name.Equals(AppName, StringComparison.Ordinal)
        || (name.StartsWith(AppName + " - ", StringComparison.Ordinal) && name.Length > AppName.Length + 3);

    private static string[] List(Func<string[]> list)
    {
        try
        {
            return list();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }
}
