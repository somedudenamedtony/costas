// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Radios;

/// <summary>
/// Where each radio window keeps its data. The first radio uses the main data folder (<c>%LOCALAPPDATA%\Costas</c>);
/// every other radio has its own folder under <c>radios\&lt;name&gt;</c> in it, with its own settings, log, journal and
/// lock, so two copies of Costas can run side by side, one per radio.
/// </summary>
public sealed class RadioFolders
{
    /// <summary>The folder under the main data folder that holds the other radios' folders.</summary>
    public const string FolderName = "radios";

    /// <summary>Radios kept under <paramref name="baseRoot"/>, the main data folder.</summary>
    public RadioFolders(string baseRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseRoot);
        BaseRoot = baseRoot;
    }

    /// <summary>The main data folder, which the first radio (no name) uses.</summary>
    public string BaseRoot { get; }

    /// <summary>The folder that holds the other radios.</summary>
    public string RadiosRoot => Path.Combine(BaseRoot, FolderName);

    /// <summary>The data folder for <paramref name="radio"/>, or the main folder when it is null.</summary>
    public string RootFor(string? radio)
    {
        if (radio is null) return BaseRoot;
        if (!RadioNames.IsValid(radio)) throw new ArgumentException($"\"{radio}\" cannot name a radio.", nameof(radio));
        return Path.Combine(RadiosRoot, radio);
    }

    /// <summary>The names of the radios that have a folder, sorted (folders with names that are not allowed are left out).</summary>
    public IReadOnlyList<string> List()
    {
        if (!Directory.Exists(RadiosRoot)) return [];
        try
        {
            return [.. Directory.EnumerateDirectories(RadiosRoot)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(RadioNames.IsValid)
                .Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// The existing radio whose name matches <paramref name="name"/> ignoring case (folder names are not case-sensitive
    /// on Windows), or null.
    /// </summary>
    public string? Find(string name) => List().FirstOrDefault(n => string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase));
}
