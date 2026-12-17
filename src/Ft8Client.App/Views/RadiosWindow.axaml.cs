// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ft8Client.App.Services;

namespace Ft8Client.App.Views;

/// <summary>☰ › Radios: opens and adds radio windows (<see cref="ViewModels.RadiosViewModel"/>).</summary>
public partial class RadiosWindow : Window
{
    /// <summary>Creates the window.</summary>
    public RadiosWindow()
    {
        InitializeComponent();
        WindowZoom.Attach(this);
        // Another window may have opened or closed since this one was made.
        Activated += (_, _) => (DataContext as ViewModels.RadiosViewModel)?.Refresh();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
