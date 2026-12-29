// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia.Controls;

namespace Ft8Client.App.Views;

/// <summary>
/// The radio's settings in one row: power, a FlexRadio's amplifier and tuner, Tune, the transmit offset and Auto-select.
/// Operate shows it in the contact card; the other views show it in the bottom bar.
/// </summary>
public partial class RadioControls : UserControl
{
    /// <summary>How strongly the line between the two groups shows: the secondary text colour, softened.</summary>
    internal const double ShownOpacity = 0.45;

    /// <summary>Creates the control.</summary>
    public RadioControls()
    {
        InitializeComponent();
        Row.LayoutUpdated += (_, _) => UpdateDivider();
    }

    /// <summary>
    /// The line between the radio's settings and the transmit offset only means something with Tune to its left. When the
    /// row wraps and the offset starts a line, the line fades. Opacity, not visibility, so its width stays and the wrap
    /// does not flip back and forth.
    /// </summary>
    internal void UpdateDivider() => TxDivider.Opacity = TxGroup.Bounds.X < 1 ? 0 : ShownOpacity;
}
