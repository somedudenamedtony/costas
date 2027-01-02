// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Secrets;

/// <summary>Names of the secrets the app keeps.</summary>
public static class SecretNames
{
    /// <summary>Prefix for every credential the app writes.</summary>
    public const string Prefix = "Costas:";

    /// <summary>Prefix used before the rename to Costas.</summary>
    public const string LegacyPrefix = "Ft8Client:";

    /// <summary>Every name the app uses for these station profiles.</summary>
    public static IEnumerable<string> All(IEnumerable<string> profileIds) =>
        profileIds.SelectMany(id => new[] { QrzLogbookKey(id), EqslUsername(id), EqslPassword(id), CloudlogKey(id), ClubLogToken(id), ClubLogPassword(id), HrdLogCode(id), LotwPassword(id) })
            .Append(QrzUsername).Append(QrzPassword).Append(HamQthUsername).Append(HamQthPassword).Append(SharedLotwPassword).Append(MqttPassword);

    /// <summary>QRZ logbook API key for a station profile (a logbook serves one callsign).</summary>
    public static string QrzLogbookKey(string profileId) => $"{Prefix}qrz-logbook-key:{profileId}";

    /// <summary>eQSL username for a station profile.</summary>
    public static string EqslUsername(string profileId) => $"{Prefix}eqsl-username:{profileId}";

    /// <summary>eQSL password for a station profile.</summary>
    public static string EqslPassword(string profileId) => $"{Prefix}eqsl-password:{profileId}";

    /// <summary>Wavelog or Cloudlog API key for a station profile.</summary>
    public static string CloudlogKey(string profileId) => $"{Prefix}cloudlog-key:{profileId}";

    /// <summary>Club Log personal REST API token for a station profile.</summary>
    public static string ClubLogToken(string profileId) => $"{Prefix}clublog-token:{profileId}";

    /// <summary>
    /// The one name every station profile's Club Log token was saved under by the build that introduced tokens (its name
    /// was written with doubled braces, so it held no profile id). Kept only so start-up can move it to a profile.
    /// </summary>
    public const string MisnamedClubLogToken = "{Prefix}clublog-token:{profileId}";

    /// <summary>Obsolete application password, retained for credential cleanup and redaction only.</summary>
    public static string ClubLogPassword(string profileId) => $"{Prefix}clublog-password:{profileId}";

    /// <summary>HRDLog.net upload code for a station profile.</summary>
    public static string HrdLogCode(string profileId) => $"{Prefix}hrdlog-code:{profileId}";

    /// <summary>QRZ XML username.</summary>
    public const string QrzUsername = Prefix + "qrz-username";

    /// <summary>QRZ XML password.</summary>
    public const string QrzPassword = Prefix + "qrz-password";

    /// <summary>HamQTH callsign for free callsign lookups outside the US.</summary>
    public const string HamQthUsername = Prefix + "hamqth-username";

    /// <summary>HamQTH password, or a HamQTH API key (<c>hqk_…</c>).</summary>
    public const string HamQthPassword = Prefix + "hamqth-password";

    /// <summary>LoTW website password for a station profile (for downloading its confirmations).</summary>
    public static string LotwPassword(string profileId) => $"{Prefix}lotw-password:{profileId}";

    /// <summary>The one LoTW password every profile shared before each had its own; moved by <c>LegacyMigration.SplitLotwPassword</c>.</summary>
    public const string SharedLotwPassword = Prefix + "lotw-password";

    /// <summary>Password for the MQTT broker that station events are published to.</summary>
    public const string MqttPassword = Prefix + "mqtt-password";

    /// <summary>Hashes of the tokens of phones paired for remote control.</summary>
    public const string RemoteDevices = Prefix + "remote-devices";

    /// <summary>The password hash of a remote-page user (<c>PasswordHash</c>), by the user's id.</summary>
    public static string RemotePassword(string userId) => $"{Prefix}remote-password:{userId}";

    /// <summary>The hashes of the devices a remote-page user is signed in on (<c>UserSessions</c>), by the user's id.</summary>
    public static string RemoteSessions(string userId) => $"{Prefix}remote-sessions:{userId}";

    /// <summary>
    /// The logins read on the UI thread (the station list asks for the QRZ login, Settings shows them all), so the app
    /// can read them once in the background at start and the window does not wait on a slow keyring.
    /// </summary>
    public static IReadOnlyList<string> ReadOnScreen(IEnumerable<string> profileIds)
    {
        var names = new List<string> { QrzUsername, QrzPassword, HamQthUsername, HamQthPassword, MqttPassword };
        foreach (var id in profileIds)
            names.AddRange([QrzLogbookKey(id), EqslUsername(id), EqslPassword(id), CloudlogKey(id), ClubLogToken(id), HrdLogCode(id), LotwPassword(id)]);
        return names;
    }
}
