// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Radios;

/// <summary>
/// Rules for the name of a radio window (<c>--radio 9700</c>). The name is also the name of its data folder, so it must
/// be a safe folder name on Windows and Linux.
/// </summary>
public static class RadioNames
{
    /// <summary>Longest name allowed.</summary>
    public const int MaxLength = 32;

    // Names Windows keeps for devices; a folder with one of these names cannot be made or opened, and on Windows 10
    // neither can one where such a name is followed by a dot and more ("COM1.9700").
    private static readonly string[] Reserved =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>
    /// Why <paramref name="name"/> cannot name a radio, in English (the caller translates it with the same key), or null
    /// when it can. Letters, digits, spaces, '-', '_' and '.' are allowed; it may not start or end with a space or a dot.
    /// </summary>
    public static RadioNameProblem? Problem(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return RadioNameProblem.Empty;
        if (name.Length > MaxLength) return RadioNameProblem.TooLong;
        if (name[0] is ' ' or '.' || name[^1] is ' ' or '.') return RadioNameProblem.Edges;
        foreach (var c in name)
            if (!(char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.')) return RadioNameProblem.Characters;
        var stem = name.Split('.')[0].TrimEnd(' ');
        if (Reserved.Contains(stem, StringComparer.OrdinalIgnoreCase)) return RadioNameProblem.Reserved;
        return null;
    }

    /// <summary>True when <paramref name="name"/> can name a radio.</summary>
    public static bool IsValid(string? name) => Problem(name) is null;
}
