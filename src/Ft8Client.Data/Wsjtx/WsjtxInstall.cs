// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// One WSJT-X set-up on this computer: plain WSJT-X, or one started with <c>--rig-name</c>, which keeps its own settings
/// file and data folder (<c>WSJT-X - IC-9700.ini</c>, <c>WSJT-X - IC-9700\</c>).
/// </summary>
/// <param name="Name">The application name WSJT-X used: <c>WSJT-X</c> or <c>WSJT-X - &lt;rig name&gt;</c>.</param>
/// <param name="SettingsFile">The settings file, or null when there is none.</param>
/// <param name="DataFolder">The data folder holding <c>ALL.TXT</c> and <c>wsjtx_log.adi</c>, or null when there is none.</param>
public sealed record WsjtxInstall(string Name, string? SettingsFile, string? DataFolder)
{
    /// <summary>The rig name given with <c>--rig-name</c>, or null for plain WSJT-X.</summary>
    public string? RigName => Name.Length > WsjtxLocator.AppName.Length + 3 ? Name[(WsjtxLocator.AppName.Length + 3)..] : null;

    /// <summary>The log WSJT-X keeps, or null when it has none.</summary>
    public string? LogFile => DataFolder is null ? null : File.Exists(Path.Combine(DataFolder, WsjtxLocator.LogFileName)) ? Path.Combine(DataFolder, WsjtxLocator.LogFileName) : null;
}
