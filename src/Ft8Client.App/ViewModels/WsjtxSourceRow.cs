// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using CommunityToolkit.Mvvm.ComponentModel;
using Ft8Client.App.Localization;
using Ft8Client.Data.Wsjtx;

namespace Ft8Client.App.ViewModels;

/// <summary>One WSJT-X set-up offered for moving in: its log and its <c>ALL.TXT</c> files.</summary>
public sealed partial class WsjtxSourceRow : ObservableObject
{
    /// <summary>Creates the row, measuring the files.</summary>
    public WsjtxSourceRow(WsjtxInstall install)
    {
        Install = install;
        DecodeFiles = AllTxtImporter.FilesIn(install.DataFolder);
        LogBytes = Size(install.LogFile);
        DecodeBytes = DecodeFiles.Sum(f => Size(f));
    }

    /// <summary>The WSJT-X set-up.</summary>
    public WsjtxInstall Install { get; }

    /// <summary>Its <c>ALL.TXT</c> files.</summary>
    public IReadOnlyList<string> DecodeFiles { get; }

    /// <summary>Size of its log, 0 when it has none.</summary>
    public long LogBytes { get; }

    /// <summary>Size of its <c>ALL.TXT</c> files together.</summary>
    public long DecodeBytes { get; }

    /// <summary>True when it has a log or decodes to bring in.</summary>
    public bool HasData => Install.LogFile is not null || DecodeFiles.Count > 0;

    /// <summary>Bring this one in.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    /// <summary>The set-up's name.</summary>
    public string Name => Install.Name;

    /// <summary>What it holds: <c>Log 120 KB · Decodes: 2 files, 840 MB · C:\Users\…\WSJT-X</c>.</summary>
    public string Details
    {
        get
        {
            var parts = new List<string>
            {
                Install.LogFile is null ? Loc.T("No log") : Loc.F("Log {0}", FormatSize(LogBytes)),
                DecodeFiles.Count == 0 ? Loc.T("No decodes") : Loc.F("Decodes: {0} files, {1}", DecodeFiles.Count, FormatSize(DecodeBytes)),
            };
            if (Install.DataFolder is { } folder) parts.Add(folder);
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Bytes as KB, MB or GB.</summary>
    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 * 1024 => Loc.F("{0:N0} KB", Math.Max(1, (bytes + 1023) / 1024)),
        < 1024L * 1024 * 1024 => Loc.F("{0:N0} MB", bytes / (1024 * 1024.0)),
        _ => Loc.F("{0:N1} GB", bytes / (1024 * 1024 * 1024.0)),
    };

    private static long Size(string? path)
    {
        try
        {
            return path is null ? 0 : new FileInfo(path).Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
