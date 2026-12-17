// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using CommunityToolkit.Mvvm.ComponentModel;

namespace Ft8Client.App.ViewModels;

/// <summary>One radio in the Radios window: its name, whether its window is open, and what the button does.</summary>
public sealed partial class RadioRow : ObservableObject
{
    /// <summary>A row for <paramref name="radio"/> (null: the main radio).</summary>
    public RadioRow(string? radio, string name, bool isThis)
    {
        Radio = radio;
        Name = name;
        IsThis = isThis;
    }

    /// <summary>The radio's name, or null for the main radio.</summary>
    public string? Radio { get; }

    /// <summary>The name shown.</summary>
    public string Name { get; }

    /// <summary>True for the radio this window runs.</summary>
    public bool IsThis { get; }

    /// <summary>"This window", "Open" or "Closed".</summary>
    [ObservableProperty]
    public partial string State { get; set; } = string.Empty;

    /// <summary>The button's text: Open, or Show for a window that is open already.</summary>
    [ObservableProperty]
    public partial string Action { get; set; } = string.Empty;

    /// <summary>False for this window's own row, which has no button.</summary>
    public bool HasAction => !IsThis;
}
