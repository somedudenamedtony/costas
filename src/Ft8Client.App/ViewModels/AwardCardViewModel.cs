// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using CommunityToolkit.Mvvm.ComponentModel;

namespace Ft8Client.App.ViewModels;

/// <summary>One award card on the Awards view.</summary>
/// <param name="Title">"DXCC".</param>
/// <param name="About">"Countries, any band".</param>
/// <param name="Headline">"187 worked · 142 confirmed".</param>
/// <param name="Goal">"100 confirmed for the award · 340 in all".</param>
/// <param name="Confirmed">Confirmed share of the goal, 0 to 1.</param>
/// <param name="Worked">Worked share of the goal, 0 to 1.</param>
/// <param name="Missing">"Still needed: Alaska, Hawaii", or blank.</param>
/// <param name="MissingTip">The full list for the tooltip, or blank.</param>
/// <param name="Unconfirmed">"Worked, not confirmed yet: Ohio", or blank.</param>
public sealed partial class AwardCardViewModel(string Title, string About, string Headline, string Goal, double Confirmed, double Worked,
                                               string Missing, string MissingTip, string Unconfirmed) : ObservableObject
{
    /// <summary>"DXCC".</summary>
    public string Title { get; } = Title;

    /// <summary>"Countries, any band".</summary>
    public string About { get; } = About;

    /// <summary>"187 worked · 142 confirmed".</summary>
    public string Headline { get; } = Headline;

    /// <summary>"100 confirmed for the award · 340 in all".</summary>
    public string Goal { get; } = Goal;

    /// <summary>Confirmed share of the goal, 0 to 1.</summary>
    public double Confirmed { get; } = Confirmed;

    /// <summary>Worked share of the goal, 0 to 1.</summary>
    public double Worked { get; } = Worked;

    /// <summary>"Still needed: Alaska, Hawaii", or blank.</summary>
    public string Missing { get; } = Missing;

    /// <summary>The full list for the tooltip, or blank.</summary>
    public string MissingTip { get; } = MissingTip;

    /// <summary>"Worked, not confirmed yet: Ohio", or blank.</summary>
    public string Unconfirmed { get; } = Unconfirmed;

    /// <summary>Which award the card is, for the details on the right: "dxcc", "was", "qrz-mrc" and so on.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>The card whose details the right side shows.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>The missing line is shown.</summary>
    public bool HasMissing => Missing.Length > 0;

    /// <summary>The unconfirmed line is shown.</summary>
    public bool HasUnconfirmed => Unconfirmed.Length > 0;
}
