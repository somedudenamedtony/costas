// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text;
using Serilog;

namespace Ft8Client.App.Services;

/// <summary>
/// The AppImage's own Costas entry in the desktop's menu. An AppImage adds none by itself, so a station that moved from the
/// .deb kept starting the .deb's old copy from the menu, and that copy never updates (owner request 2026-12-22). The
/// AppImage writes <c>~/.local/share/applications/costas.desktop</c> pointing at itself at each start, so the entry follows
/// the file if it is moved. It has the same name as the .deb's entry (/usr/share/applications/costas.desktop), and the
/// user's own folder wins over the system's, so the menu shows one Costas: the copy that updates.
/// </summary>
public static class LinuxMenuEntry
{
    /// <summary>The entry's file name: the same desktop file id as the .deb's, so it takes that entry's place.</summary>
    public const string FileName = "costas.desktop";

    /// <summary>The icon's name; the .deb installs one with the same name in the system's icon theme.</summary>
    public const string IconName = "costas";

    // Marks an entry this class wrote, so it is kept up to date and never confused with one the operator made.
    internal const string Marker = "X-Costas-AppImage=true";

    /// <summary>
    /// Writes (or refreshes) the menu entry for <paramref name="appImage"/> under <paramref name="dataHome"/>
    /// (<see cref="DataHome"/>), and its icon from <paramref name="iconSource"/> when that file exists. Leaves alone an
    /// entry of the same name that starts something other than Costas. Returns the entry's path when it is now right,
    /// or null when it was left alone or could not be written. Never throws for file errors.
    /// </summary>
    public static string? Ensure(string appImage, string? iconSource, string dataHome)
    {
        if (!Path.IsPathRooted(appImage) || appImage.Contains('\n', StringComparison.Ordinal) || appImage.Contains('\r', StringComparison.Ordinal))
            return null;
        try
        {
            var apps = Path.Combine(dataHome, "applications");
            var path = Path.Combine(apps, FileName);
            var content = Content(appImage);
            if (File.Exists(path))
            {
                var existing = File.ReadAllText(path);
                if (existing == content) return path;
                if (!MayReplace(existing))
                {
                    Log.Information("Left the menu entry {Path} alone: it does not start Costas", path);
                    return null;
                }
            }
            Directory.CreateDirectory(apps);
            WriteIcon(iconSource, dataHome);
            var temp = path + ".tmp";
            File.WriteAllText(temp, content, new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
            Log.Information("Menu entry {Path} now starts {AppImage}", path, appImage);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Information("Could not write the menu entry: {Error}", ex.Message);
            return null;
        }
    }

    /// <summary>The folder for the user's menu entries and icons: $XDG_DATA_HOME, or ~/.local/share.</summary>
    public static string DataHome()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return !string.IsNullOrEmpty(xdg) && Path.IsPathRooted(xdg)
            ? xdg
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
    }

    /// <summary>The entry for <paramref name="appImage"/>.</summary>
    internal static string Content(string appImage) =>
        "[Desktop Entry]\n" +
        "Type=Application\n" +
        "Name=Costas\n" +
        "Comment=FT8, FT4 and FT2 for amateur radio\n" +
        $"Exec={ExecQuote(appImage)}\n" +
        // The menu hides the entry once the AppImage is gone, rather than offer one that does nothing.
        $"TryExec={EscapeString(appImage)}\n" +
        $"Icon={IconName}\n" +
        "Terminal=false\n" +
        "Categories=HamRadio;Network;\n" +
        Marker + "\n";

    /// <summary>
    /// True when the entry already there may be replaced: one this class wrote, or another Costas entry (the operator's
    /// own for a tarball, which now starts an old copy). An entry that starts anything else is the operator's and is kept.
    /// </summary>
    internal static bool MayReplace(string existing)
    {
        var lines = existing.Split('\n').Select(l => l.TrimEnd('\r'));
        if (lines.Any(l => l == Marker)) return true;
        var exec = lines.FirstOrDefault(l => l.StartsWith("Exec=", StringComparison.Ordinal));
        if (exec is null) return false;
        var program = FirstWord(exec["Exec=".Length..]);
        var name = Path.GetFileName(program);
        return name.Equals("costas", StringComparison.OrdinalIgnoreCase)
            || (name.StartsWith("costas", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".appimage", StringComparison.OrdinalIgnoreCase));
    }

    // The Exec line's program: the first word, quoted or not. The value is a string first (\\ is one backslash), then
    // the quoting of ExecQuote applies.
    private static string FirstWord(string value)
    {
        var exec = UnescapeString(value).TrimStart();
        if (!exec.StartsWith('"')) return exec.Split(' ', 2)[0];
        var sb = new StringBuilder();
        for (var i = 1; i < exec.Length; i++)
        {
            var c = exec[i];
            if (c == '"') break;
            if (c == '\\' && i + 1 < exec.Length) c = exec[++i];
            sb.Append(c);
        }
        return sb.ToString();
    }

    // A string value as the Desktop Entry spec reads it: \s, \n, \t, \r and \\ escapes.
    private static string UnescapeString(string value)
    {
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length)
            {
                sb.Append(value[i]);
                continue;
            }
            var c = value[++i];
            sb.Append(c switch { 's' => ' ', 'n' => '\n', 't' => '\t', 'r' => '\r', _ => c });
        }
        return sb.ToString();
    }

    /// <summary>
    /// <paramref name="path"/> as an Exec program, by the Desktop Entry spec: in double quotes with ", `, $ and \ escaped by
    /// a backslash, % doubled, and then every backslash doubled again because the value is a string first.
    /// </summary>
    internal static string ExecQuote(string path)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in path)
        {
            switch (c)
            {
                case '"' or '`' or '$':
                    sb.Append(@"\\").Append(c);
                    break;
                case '\\':
                    sb.Append(@"\\\\");
                    break;
                case '%':
                    sb.Append("%%");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    // A plain string value: only the backslash needs escaping (newlines were refused).
    private static string EscapeString(string value) => value.Replace(@"\", @"\\", StringComparison.Ordinal);

    // The 256 px icon in the user's icon theme, so Icon=costas finds it without the .deb.
    private static void WriteIcon(string? iconSource, string dataHome)
    {
        if (iconSource is null || !File.Exists(iconSource)) return;
        var icons = Path.Combine(dataHome, "icons", "hicolor", "256x256", "apps");
        var target = Path.Combine(icons, IconName + ".png");
        var bytes = File.ReadAllBytes(iconSource);
        if (File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) return;
        Directory.CreateDirectory(icons);
        File.WriteAllBytes(target, bytes);
    }
}
