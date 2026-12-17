// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// One WSJT-X configuration as read from its settings file: the station, radio and sound card settings Costas can use.
/// Every value is as WSJT-X stored it, or null when the file does not have it or Costas could not read it.
/// </summary>
public sealed record WsjtxConfiguration
{
    /// <summary>The configuration's name in WSJT-X (<c>Default</c> unless the operator made others).</summary>
    public required string Name { get; init; }

    /// <summary>True for the configuration WSJT-X had open when it last closed.</summary>
    public bool IsCurrent { get; init; }

    /// <summary>My Call.</summary>
    public string? Callsign { get; init; }

    /// <summary>My Grid.</summary>
    public string? Grid { get; init; }

    /// <summary>
    /// The radio as WSJT-X names it: a Hamlib manufacturer and model (<c>Icom IC-7300</c>), <c>None</c>, or one of WSJT-X's
    /// own (<c>DX Lab Suite Commander</c>, <c>Ham Radio Deluxe</c>, <c>OmniRig Rig 1</c>).
    /// </summary>
    public string? Rig { get; init; }

    /// <summary>The CAT serial port (<c>COM4</c>, <c>/dev/ttyUSB0</c>).</summary>
    public string? SerialPort { get; init; }

    /// <summary>The CAT network server (<c>127.0.0.1:4532</c>), for network radios and programs.</summary>
    public string? NetworkAddress { get; init; }

    /// <summary>The CAT serial speed.</summary>
    public int? Baud { get; init; }

    /// <summary>How WSJT-X keys the radio, as Costas stores it: <c>cat</c>, <c>dtr</c>, <c>rts</c> or <c>vox</c>.</summary>
    public string? Ptt { get; init; }

    /// <summary>The serial port whose DTR or RTS line keys the radio, when it is not the CAT port.</summary>
    public string? PttPort { get; init; }

    /// <summary>
    /// Hamlib settings for the serial options set away from their defaults in WSJT-X (handshake, data and stop bits,
    /// DTR and RTS held on or off), as Costas's Hamlib settings box takes them, or null when every one is the default.
    /// </summary>
    public string? HamlibConfig { get; init; }

    /// <summary>The sound card WSJT-X receives from.</summary>
    public string? AudioIn { get; init; }

    /// <summary>The sound card WSJT-X transmits to.</summary>
    public string? AudioOut { get; init; }
}
