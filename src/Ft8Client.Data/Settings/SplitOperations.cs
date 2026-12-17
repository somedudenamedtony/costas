// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Settings;

/// <summary>The values of <see cref="OperatingSettings.SplitOperation"/>, as WSJT-X names them.</summary>
public static class SplitOperations
{
    /// <summary>No split: the transmit audio goes out at the chosen offset on the receive dial.</summary>
    public const string None = "None";

    /// <summary>The radio's own split: transmit on the second VFO, moved so the audio stays between 1500 and 2000 Hz.</summary>
    public const string Rig = "Rig";

    /// <summary>Costas moves the dial itself for each transmission and puts it back afterwards.</summary>
    public const string FakeIt = "Fake It";

    /// <summary>A stored value as one of the three, None for anything else.</summary>
    public static string Normalize(string? value) => value is Rig or FakeIt ? value : None;
}
