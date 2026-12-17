// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// Reads the configurations in a WSJT-X settings file (<c>WSJT-X.ini</c>). The open configuration's settings are in the
/// <c>Configuration</c> group and named by <c>MultiSettings/CurrentName</c>; each other configuration is kept under
/// <c>MultiSettings/&lt;name&gt;/Configuration</c>. Enumerations (PTT method, handshake, data and stop bits) are stored
/// as <c>@Variant(…)</c> holding the enumerator's name, such as <c>PTT_method_DTR</c> (docs/08-open-questions.md).
/// </summary>
public static class WsjtxSettingsReader
{
    /// <summary>The name WSJT-X gives a configuration the operator never renamed.</summary>
    public const string DefaultName = "Default";

    private const string Group = "Configuration/";
    private const string Multi = "MultiSettings/";

    /// <summary>Reads every configuration, the open one first. Empty when the file has no station or radio settings.</summary>
    public static IReadOnlyList<WsjtxConfiguration> Read(QtIniFile ini)
    {
        ArgumentNullException.ThrowIfNull(ini);
        var result = new List<WsjtxConfiguration>();
        var currentName = Clean(ini.Get(Multi + "CurrentName")) ?? DefaultName;
        var current = ReadOne(ini, Group, currentName, isCurrent: true);
        if (current is not null) result.Add(current);
        var others = ini.Keys
            .Where(k => k.StartsWith(Multi, StringComparison.Ordinal))
            .Select(k => k[Multi.Length..])
            .Select(k => k.IndexOf("/" + Group, StringComparison.Ordinal) is var i and > 0 ? k[..i] : null)
            .OfType<string>()
            .Where(n => n != currentName)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase);
        foreach (var name in others)
        {
            var c = ReadOne(ini, Multi + name + "/" + Group, name, isCurrent: false);
            if (c is not null) result.Add(c);
        }
        return result;
    }

    /// <summary>Reads the file at <paramref name="path"/>. I/O errors propagate.</summary>
    public static IReadOnlyList<WsjtxConfiguration> Read(string path) => Read(QtIniFile.Load(path));

    private static WsjtxConfiguration? ReadOne(QtIniFile ini, string prefix, string name, bool isCurrent)
    {
        string? Get(string key) => Clean(ini.Get(prefix + key));
        var call = Get("MyCall");
        var rig = Get("Rig");
        var audioIn = Get("SoundInName");
        var audioOut = Get("SoundOutName");
        if (call is null && rig is null && audioIn is null && audioOut is null) return null;
        var serial = Get("CATSerialPort");
        var ptt = PttMethod(ini.Get(prefix + "PTTMethod"));
        var pttPort = Get("PTTport");
        // "CAT" is WSJT-X's word for the lines of the CAT port itself, which is what Costas does with no PTT port set.
        if (ptt is not ("dtr" or "rts") || pttPort is null || pttPort.Equals("CAT", StringComparison.OrdinalIgnoreCase)
            || pttPort.Equals(serial, StringComparison.OrdinalIgnoreCase)) pttPort = null;
        return new WsjtxConfiguration
        {
            Name = name,
            IsCurrent = isCurrent,
            Callsign = call?.ToUpperInvariant(),
            Grid = Get("MyGrid"),
            Rig = rig,
            SerialPort = serial,
            NetworkAddress = Get("CATNetworkPort"),
            Baud = int.TryParse(Get("CATSerialRate"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var b) && b > 0 ? b : null,
            Ptt = ptt,
            PttPort = pttPort,
            HamlibConfig = HamlibConfig(ini, prefix),
            AudioIn = audioIn,
            AudioOut = audioOut,
        };
    }

    /// <summary>
    /// The PTT method in a stored value, as Costas names it: the enumerator's name inside <c>@Variant(…)</c>, or the
    /// enumerator's number (0 VOX, 1 CAT, 2 DTR, 3 RTS) if a version stored a plain number. Null for anything else.
    /// </summary>
    public static string? PttMethod(string? stored) => Enumerator(stored, "PTT_method_", ["VOX", "CAT", "DTR", "RTS"])?.ToLowerInvariant();

    /// <summary>
    /// The Hamlib settings for WSJT-X's serial options that are not at their defaults: handshake
    /// (<c>serial_handshake</c>), data and stop bits, and DTR or RTS held on or off (<c>dtr_state</c>, <c>rts_state</c>).
    /// Null when they are all at their defaults.
    /// </summary>
    public static string? HamlibConfig(QtIniFile ini, string prefix)
    {
        ArgumentNullException.ThrowIfNull(ini);
        var parts = new List<string>();
        switch (Enumerator(ini.Get(prefix + "CATHandshake"), "handshake_", ["default", "none", "XonXoff", "hardware"]))
        {
            case "none": parts.Add("serial_handshake=None"); break;
            case "XonXoff": parts.Add("serial_handshake=XONXOFF"); break;
            case "hardware": parts.Add("serial_handshake=Hardware"); break;
        }
        var dataBits = Enumerator(ini.Get(prefix + "CATDataBits"), "", ["seven_data_bits", "eight_data_bits"], first: 7);
        if (dataBits == "seven_data_bits") parts.Add("data_bits=7");
        else if (dataBits == "eight_data_bits") parts.Add("data_bits=8");
        var stopBits = Enumerator(ini.Get(prefix + "CATStopBits"), "", ["one_stop_bit", "two_stop_bits"], first: 1);
        if (stopBits == "one_stop_bit") parts.Add("stop_bits=1");
        else if (stopBits == "two_stop_bits") parts.Add("stop_bits=2");
        if (IsTrue(ini.Get(prefix + "CATForceDTR"))) parts.Add("dtr_state=" + (IsTrue(ini.Get(prefix + "DTR")) ? "ON" : "OFF"));
        if (IsTrue(ini.Get(prefix + "CATForceRTS"))) parts.Add("rts_state=" + (IsTrue(ini.Get(prefix + "RTS")) ? "ON" : "OFF"));
        return parts.Count == 0 ? null : string.Join(',', parts);
    }

    // The enumerator named in a stored value: the text after `prefix` when it is one of `names`, or a plain number
    // counted from `first`. Matching the name rather than the bytes around it reads both Qt 5's and Qt 6's @Variant.
    private static string? Enumerator(string? stored, string prefix, IReadOnlyList<string> names, int first = 0)
    {
        if (string.IsNullOrWhiteSpace(stored)) return null;
        if (int.TryParse(stored.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            return n - first >= 0 && n - first < names.Count ? names[n - first] : null;
        // The length byte before the name can be a printable character, so only the end of the name is checked.
        foreach (var name in names)
        {
            var word = prefix + name;
            for (var i = stored.IndexOf(word, StringComparison.Ordinal); i >= 0; i = stored.IndexOf(word, i + 1, StringComparison.Ordinal))
            {
                var end = i + word.Length;
                if (end == stored.Length || !(char.IsAsciiLetterOrDigit(stored[end]) || stored[end] == '_')) return name;
            }
        }
        return null;
    }

    private static bool IsTrue(string? v) => v?.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) == true;

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
