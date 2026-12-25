// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ft8Client.App.Localization;
using Ft8Client.App.Services;

namespace Ft8Client.App.ViewModels;

/// <summary>
/// The bar shown on Linux after a run that did not close properly (issue #311: a whole-PC freeze on built-in graphics
/// that drawing with the CPU avoided). It offers Settings › Appearance › Drawing in one click, so the operator need not
/// know the setting exists. Nothing changes until they click; "Not now" hides it until the next bad exit.
/// </summary>
public sealed partial class DrawingOfferViewModel : ObservableObject
{
    private readonly Action _turnOn;

    /// <summary>Creates the bar, shown when <paramref name="show"/>; <paramref name="turnOn"/> saves the setting.</summary>
    public DrawingOfferViewModel(bool show, Action turnOn)
    {
        _turnOn = turnOn;
        Visible = show;
    }

    /// <summary>Shown until answered.</summary>
    [ObservableProperty]
    public partial bool Visible { get; set; }

    /// <summary>The offer, then what happens after the click.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = Loc.T("Costas did not close properly last time. If the screen froze, drawing with the CPU instead of the graphics card usually stops it happening again.");

    /// <summary>True once the setting is on: the buttons go and the bar says it takes effect at the next start.</summary>
    [ObservableProperty]
    public partial bool Done { get; set; }

    /// <summary>Turns on drawing with the CPU, from the next start (the renderer is chosen as Costas opens).</summary>
    [RelayCommand]
    private void TurnOn()
    {
        if (Done) return;
        _turnOn();
        Done = true;
        Text = Loc.T("Costas will draw with the CPU from the next time it starts. You can change this in Settings › Appearance › Drawing.");
    }

    /// <summary>Hides the bar until the next run that does not close properly.</summary>
    [RelayCommand]
    private void Dismiss() => Visible = false;
}
