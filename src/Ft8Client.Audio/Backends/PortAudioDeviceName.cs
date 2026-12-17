// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.Audio.Backends;

/// <summary>How a PortAudio device is shown to the operator.</summary>
internal static class PortAudioDeviceName
{
    /// <summary>
    /// The device's own name for the system's usual host API (ALSA on Linux, Core Audio on macOS, the only one there),
    /// with the host API after it otherwise.
    /// </summary>
    public static string Shown(string name, string hostName) =>
        hostName is "ALSA" or "Core Audio" ? name : $"{name} ({hostName})";
}
