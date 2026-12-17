// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ft8Client.App.Localization;
using Ft8Client.App.Services;
using Ft8Client.Data.Radios;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;
using Serilog;

namespace Ft8Client.App.ViewModels;

/// <summary>
/// ☰ › Radios: one Costas window per radio (an HF rig and a VHF/UHF rig side by side), each with its own settings, log
/// and saved logins. Lists the radios, opens or shows their windows, and makes new ones.
/// </summary>
public sealed partial class RadiosViewModel : ObservableObject
{
    private readonly RadioFolders _folders;
    private readonly string? _self;
    private readonly Func<AppSettings> _settings;
    private readonly ISecretStore _secrets;
    private readonly ISecretStore _platformSecrets;
    private readonly Func<string?, bool> _open;

    /// <summary>The Radios window for the window running <paramref name="self"/> (null: the main radio).</summary>
    /// <param name="folders">Where the radios keep their data.</param>
    /// <param name="self">This window's radio.</param>
    /// <param name="settings">This window's settings, the starting point for a new radio.</param>
    /// <param name="secrets">This window's saved logins.</param>
    /// <param name="platformSecrets">The whole credential store, where the new radio's logins go.</param>
    /// <param name="open">Starts a radio's window; false when it could not.</param>
    public RadiosViewModel(RadioFolders folders, string? self, Func<AppSettings> settings, ISecretStore secrets, ISecretStore platformSecrets,
                           Func<string?, bool> open)
    {
        _folders = folders;
        _self = self;
        _settings = settings;
        _secrets = secrets;
        _platformSecrets = platformSecrets;
        _open = open;
        Refresh();
    }

    /// <summary>The radios: the main one first, then the others by name.</summary>
    public ObservableCollection<RadioRow> Rows { get; } = [];

    /// <summary>The new radio's name.</summary>
    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    /// <summary>Start the new radio from this window's station, logbooks and logins (the radio and sound start fresh).</summary>
    [ObservableProperty]
    public partial bool CopyFromThis { get; set; } = true;

    /// <summary>Why the last action did not work, or empty.</summary>
    [ObservableProperty]
    public partial string Problem { get; set; } = string.Empty;

    /// <summary>What the last action did, or empty.</summary>
    [ObservableProperty]
    public partial string Done { get; set; } = string.Empty;

    /// <summary>The name shown for <paramref name="radio"/>.</summary>
    public static string NameOf(string? radio) => radio ?? Loc.T("Main radio");

    /// <summary>Reads which radios there are and which windows are open.</summary>
    [RelayCommand]
    public void Refresh()
    {
        Rows.Clear();
        foreach (var r in _folders.List().Select(r => (string?)r).Prepend(null))
        {
            var isThis = string.Equals(r, _self, StringComparison.OrdinalIgnoreCase);
            var open = isThis || SingleInstance.IsHeld(_folders.RootFor(r));
            Rows.Add(new RadioRow(r, NameOf(r), isThis)
            {
                State = isThis ? Loc.T("This window") : open ? Loc.T("Running") : Loc.T("Closed"),
                Action = open ? Loc.T("Show") : Loc.T("Open"),
            });
        }
    }

    /// <summary>Opens the radio's window, or brings it to the front when it is open already.</summary>
    [RelayCommand]
    public void OpenRadio(RadioRow? row)
    {
        if (row is null || row.IsThis) return;
        Problem = string.Empty;
        Done = string.Empty;
        var root = _folders.RootFor(row.Radio);
        if (SingleInstance.IsHeld(root))
        {
            SingleInstance.AskToShow(root);
            return;
        }
        if (_open(row.Radio)) Done = Loc.F("Opening {0}…", row.Name);
        else Problem = Loc.F("Could not start Costas for {0}. The log says why.", row.Name);
        Refresh();
    }

    /// <summary>Makes the new radio and opens its window, where the setup guide asks for its radio and sound devices.</summary>
    [RelayCommand]
    public void Create()
    {
        Problem = string.Empty;
        Done = string.Empty;
        var name = NewName.Trim();
        if (RadioNames.Problem(name) is { } why)
        {
            Problem = Describe(why);
            return;
        }
        if (_folders.Find(name) is { } existing)
        {
            Problem = Loc.F("There is already a radio called {0}.", existing);
            return;
        }
        try
        {
            RadioMaker.Create(_folders, name, CopyFromThis ? _settings() : null, _secrets, new RadioSecretStore(_platformSecrets, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Log.Warning(ex, "Could not make radio {Radio}", name);
            Problem = Loc.F("Could not make the radio's folder: {0}", ex.Message);
            return;
        }
        Log.Information("Made radio {Radio} ({How})", name, CopyFromThis ? "from this window's station" : "fresh");
        NewName = string.Empty;
        if (_open(name)) Done = Loc.F("Opening {0}. Its setup guide asks for the radio and sound devices.", name);
        else Problem = Loc.F("Could not start Costas for {0}. The log says why.", name);
        Refresh();
    }

    /// <summary>Why a name cannot be used, in words.</summary>
    public static string Describe(RadioNameProblem problem) => problem switch
    {
        RadioNameProblem.Empty => Loc.T("Type a name for the radio, such as IC-9700."),
        RadioNameProblem.TooLong => Loc.F("Use at most {0} characters.", RadioNames.MaxLength),
        RadioNameProblem.Edges => Loc.T("The name cannot start or end with a space or a dot."),
        RadioNameProblem.Characters => Loc.T("Use only letters, digits, spaces, hyphens, underscores and dots."),
        _ => Loc.T("Windows keeps that name for a device. Choose another."),
    };
}
