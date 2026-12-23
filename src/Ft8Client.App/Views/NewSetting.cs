// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;

namespace Ft8Client.App.Views;

/// <summary>
/// Marks a setting, a Logbooks section or a whole page in Settings as new, by a name listed in
/// <see cref="Services.NewSettings.Ids"/>: <c>v:NewSetting.Id="log-restore"</c>.
/// </summary>
public sealed class NewSetting : AvaloniaObject
{
    /// <summary>The name of the new setting this control is.</summary>
    public static readonly AttachedProperty<string?> IdProperty =
        AvaloniaProperty.RegisterAttached<NewSetting, Control, string?>("Id");

    /// <summary>Gets the name.</summary>
    public static string? GetId(Control c) => c.GetValue(IdProperty);

    /// <summary>Sets the name.</summary>
    public static void SetId(Control c, string? value) => c.SetValue(IdProperty, value);

    /// <summary>A blue dot, the same everywhere it is shown.</summary>
    public static Ellipse Dot(Thickness margin)
    {
        var tip = Localization.Loc.T("New setting");
        return new Ellipse
        {
            Width = 8,
            Height = 8,
            Margin = margin,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "newdot" },
            [ToolTip.TipProperty] = tip,
            [Avalonia.Automation.AutomationProperties.NameProperty] = tip,
        };
    }
}
