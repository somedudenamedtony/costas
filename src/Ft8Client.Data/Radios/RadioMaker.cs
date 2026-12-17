// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text.Json;
using Ft8Client.Core.Mqtt;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;

namespace Ft8Client.Data.Radios;

/// <summary>
/// Makes the data folder for another radio window. It can start from the window it is made in: the callsigns, grids,
/// logbook choices and saved logins come across, while the radio, the sound devices, the transmit levels and the window
/// layout start fresh, so the setup guide asks for the new radio's own. Either way it gets its own ports for the phone
/// page and radio sharing, so the two windows never try to open the same one.
/// </summary>
public static class RadioMaker
{
    /// <summary>How many ports up from the default a new radio may be given.</summary>
    public const int PortsTried = 100;

    /// <summary>
    /// Makes radio <paramref name="name"/> and returns its data folder. With <paramref name="copyFrom"/> the new radio
    /// starts from those settings, and the logins named in them are copied from <paramref name="secretsFrom"/> to
    /// <paramref name="secretsTo"/>. Throws <see cref="ArgumentException"/> for a name that is not allowed and
    /// <see cref="InvalidOperationException"/> when a radio by that name (ignoring case) is already there.
    /// </summary>
    public static string Create(RadioFolders folders, string name, AppSettings? copyFrom = null,
                                ISecretStore? secretsFrom = null, ISecretStore? secretsTo = null)
    {
        ArgumentNullException.ThrowIfNull(folders);
        name = name?.Trim() ?? string.Empty;
        if (RadioNames.Problem(name) is { } problem) throw new ArgumentException($"\"{name}\" cannot name a radio ({problem}).", nameof(name));
        if (folders.Find(name) is { } existing) throw new InvalidOperationException($"There is already a radio called {existing}.");

        var settings = copyFrom is null ? new AppSettings() : Fresh(Clone(copyFrom), name);
        var used = UsedPorts(folders);
        settings.Remote.Port = FreePort(new RemoteOptions().Port, used.Remote);
        settings.CatShare.Port = FreePort(new CatShareOptions().Port, used.CatShare);

        var root = folders.RootFor(name);
        Directory.CreateDirectory(root);
        new SettingsStore(new AppPaths(root).Settings).Save(settings);
        if (copyFrom is not null && secretsFrom is not null && secretsTo is not null) CopyLogins(settings, secretsFrom, secretsTo);
        return root;
    }

    /// <summary>The names of the saved logins that <paramref name="settings"/> uses.</summary>
    public static IEnumerable<string> LoginNames(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return SecretNames.All(settings.Profiles.Select(p => p.Id))
            .Concat(settings.Remote.Users.Select(u => SecretNames.RemotePassword(u.Id)))
            .Distinct(StringComparer.Ordinal);
    }

    // Copies each saved login the new radio's settings use. One that cannot be read or written is left for the operator
    // to enter again in Settings; the radio is made all the same.
    private static void CopyLogins(AppSettings settings, ISecretStore from, ISecretStore to)
    {
        foreach (var n in LoginNames(settings))
        {
            try
            {
                if (from.Get(n) is { Length: > 0 } value) to.Set(n, value);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                // Not copied; Settings shows it empty.
            }
        }
    }

    private static AppSettings Clone(AppSettings s) =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s, SettingsStore.Json), SettingsStore.Json) ?? new AppSettings();

    // What belongs to the radio and the window, not the station, starts again.
    private static AppSettings Fresh(AppSettings s, string radio)
    {
        foreach (var p in s.Profiles)
        {
            p.Rig = new RigSettings();
            p.Audio = new AudioSettings();
        }
        s.Window = new WindowOptions();
        s.SetupComplete = false;
        // Two windows publishing under one id would overwrite each other's sensors in Home Assistant, and two clients
        // with one client id would keep throwing each other off the broker.
        var baseId = string.IsNullOrWhiteSpace(s.Mqtt.StationId) ? s.Profile.Callsign : s.Mqtt.StationId;
        s.Mqtt.StationId = MqttStationId.From($"{baseId} {radio}");
        s.Mqtt.ClientId = string.Empty;
        return s;
    }

    private static (HashSet<int> Remote, HashSet<int> CatShare) UsedPorts(RadioFolders folders)
    {
        var remote = new HashSet<int>();
        var cat = new HashSet<int>();
        foreach (var root in folders.List().Select(folders.RootFor).Prepend(folders.BaseRoot))
        {
            // A folder with no settings yet will use the defaults.
            var file = new AppPaths(root).Settings;
            var s = File.Exists(file) ? new SettingsStore(file).Load() : new AppSettings();
            remote.Add(s.Remote.Port);
            cat.Add(s.CatShare.Port);
        }
        return (remote, cat);
    }

    private static int FreePort(int start, HashSet<int> used)
    {
        for (var p = start; p < start + PortsTried && p <= 65535; p++)
            if (!used.Contains(p)) return p;
        return start;
    }
}
