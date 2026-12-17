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
using Ft8Client.App.ViewModels;

namespace Ft8Client.App.Views;

/// <summary>Log › Move in from WSJT-X.</summary>
public partial class WsjtxMoveInWindow : Window
{
    /// <summary>Creates the window.</summary>
    public WsjtxMoveInWindow()
    {
        InitializeComponent();
        WindowZoom.Attach(this);
        // Closing stops a running move-in after its current batch; what is done is kept and the next one carries on.
        Closed += (_, _) => (DataContext as WsjtxMoveInViewModel)?.Stop();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
