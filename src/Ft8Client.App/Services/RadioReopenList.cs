// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text.Json;

namespace Ft8Client.App.Services;

/// <summary>
/// The radio windows that closed so this one could update, kept in the main data folder so the updated Costas can open
/// them again. Read once: an old list (more than <see cref="MaxAge"/>, an update that never finished) is thrown away.
/// </summary>
public static class RadioReopenList
{
    /// <summary>The file's name in the main data folder.</summary>
    public const string FileName = "reopen-after-update.json";

    /// <summary>How long a list stays good.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(15);

    // The main radio has no name; it is kept as "".
    private sealed record Saved(DateTime At, List<string> Radios);

    /// <summary>Keeps <paramref name="radios"/> (null: the main radio) to reopen after the update.</summary>
    public static void Save(string baseRoot, IEnumerable<string?> radios, DateTime utcNow)
    {
        var list = radios.Select(r => r ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var file = Path.Combine(baseRoot, FileName);
        if (list.Count == 0)
        {
            Delete(file);
            return;
        }
        Directory.CreateDirectory(baseRoot);
        File.WriteAllText(file, JsonSerializer.Serialize(new Saved(utcNow, list)));
    }

    /// <summary>
    /// The radios to reopen (null: the main radio), leaving out <paramref name="self"/>, and removes the list. Empty when
    /// there is none, it is too old or it cannot be read.
    /// </summary>
    public static IReadOnlyList<string?> Take(string baseRoot, string? self, DateTime utcNow)
    {
        var file = Path.Combine(baseRoot, FileName);
        if (!File.Exists(file)) return [];
        Saved? saved;
        try
        {
            saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            saved = null;
        }
        Delete(file);
        if (saved?.Radios is null || utcNow - saved.At > MaxAge || saved.At - utcNow > MaxAge) return [];
        return [.. saved.Radios
            .Select(r => r.Length == 0 ? null : r)
            .Where(r => r is null || Ft8Client.Data.Radios.RadioNames.IsValid(r))
            .Where(r => !string.Equals(r, self, StringComparison.OrdinalIgnoreCase))];
    }

    private static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Too old to matter next time.
        }
    }
}
