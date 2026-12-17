// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Localization;
using Ft8Client.Data.Wsjtx;

namespace Ft8Client.App.ViewModels;

/// <summary>A WSJT-X configuration Setup offers to copy from.</summary>
/// <param name="Install">The WSJT-X set-up it is in.</param>
/// <param name="Configuration">The configuration.</param>
public sealed record WsjtxChoice(WsjtxInstall Install, WsjtxConfiguration Configuration)
{
    /// <summary>What the list shows: <c>WSJT-X, configuration Default: K1ABC, Icom IC-7300</c>.</summary>
    public string Label
    {
        get
        {
            var c = Configuration;
            var what = string.Join(", ", new[] { c.Callsign, c.Rig is null or "None" ? null : c.Rig }.OfType<string>());
            var name = Loc.F("{0}, configuration {1}", Install.Name, c.Name);
            return what.Length == 0 ? name : name + ": " + what;
        }
    }
}
