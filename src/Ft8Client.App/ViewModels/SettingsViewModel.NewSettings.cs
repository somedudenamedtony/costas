// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;

namespace Ft8Client.App.ViewModels;

/// <summary>The blue "new setting" dots: which to show, and remembering the ones looked at.</summary>
public sealed partial class SettingsViewModel
{
    private IReadOnlyList<string>? _unseenNewSettings;

    /// <summary>The new settings not looked at yet, as they were when this window opened.</summary>
    public IReadOnlyList<string> UnseenNewSettings => _unseenNewSettings ??= NewSettings.Unseen(_host.Settings.Current, NewSettings.Ids);

    /// <summary>
    /// Remembers that the operator has looked at <paramref name="ids"/>, whether or not they press Save. Saves only
    /// when one of them was not already remembered.
    /// </summary>
    public void MarkNewSettingsSeen(IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0 || NewSettings.Unseen(_host.Settings.Current, ids).Count == 0) return;
        _host.Settings.Update(s => NewSettings.MarkSeen(s, ids));
    }
}
