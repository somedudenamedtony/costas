// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Reflection;
using System.Runtime.InteropServices;

namespace Ft8Client.Audio.Backends;

/// <summary>
/// Where PortAudio is loaded from. On Linux it is the distribution's <c>libportaudio.so.2</c>, found the usual way. On
/// macOS Costas carries its own <c>libportaudio.2.dylib</c> (third_party/fetch-macos.sh builds it): beside the app,
/// in the app bundle's Frameworks folder, or in third_party/portaudio/lib above a development build, then Homebrew's.
/// </summary>
internal static class PortAudioLibrary
{
    /// <summary>The file name Costas carries on macOS.</summary>
    public const string MacFileName = "libportaudio.2.dylib";

    private static int _installed;

    /// <summary>Points the PortAudio imports at <see cref="MacFileName"/> on macOS. Safe to call more than once.</summary>
    public static void EnsureResolver()
    {
        if (!OperatingSystem.IsMacOS() || Interlocked.Exchange(ref _installed, 1) == 1) return;
        NativeLibrary.SetDllImportResolver(typeof(PortAudioLibrary).Assembly, Resolve);
    }

    /// <summary>The places looked at on macOS, in order, for an app in <paramref name="baseDirectory"/>.</summary>
    public static IEnumerable<string> MacCandidates(string baseDirectory)
    {
        yield return Path.Combine(baseDirectory, MacFileName);
        // Costas.app/Contents/MacOS is the base directory; a bundle may keep libraries in Contents/Frameworks.
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "Frameworks", MacFileName));
        var dir = new DirectoryInfo(baseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
            yield return Path.Combine(dir.FullName, "third_party", "portaudio", "lib", MacFileName);
        yield return "/opt/homebrew/lib/" + MacFileName;
        yield return "/usr/local/lib/" + MacFileName;
    }

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != PortAudioNative.Library) return IntPtr.Zero;
        foreach (var candidate in MacCandidates(AppContext.BaseDirectory))
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle)) return handle;
        }
        // Nothing found: the import then fails with DllNotFoundException, which TryCreate reports.
        return IntPtr.Zero;
    }
}
