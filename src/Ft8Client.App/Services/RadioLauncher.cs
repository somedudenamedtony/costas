// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Diagnostics;
using Serilog;

namespace Ft8Client.App.Services;

/// <summary>Starts another Costas window for a radio, the same way this one was started.</summary>
public static class RadioLauncher
{
    /// <summary>The arguments that open <paramref name="radio"/> (null: the main radio) under <paramref name="home"/>.</summary>
    public static string[] Arguments(string? radio, string? home)
    {
        var a = new List<string>();
        if (home is not null) a.AddRange(["--home", home]);
        if (radio is not null) a.AddRange(["--radio", radio]);
        return [.. a];
    }

    /// <summary>
    /// How to start Costas for <paramref name="radio"/>: the AppImage when running from one (its own files vanish when
    /// this copy ends), the program itself, or <c>dotnet Costas.dll</c> in a development build.
    /// </summary>
    public static ProcessStartInfo StartInfo(string? radio, string? home, string processPath, string? entryAssembly, string? appImage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(processPath);
        var args = Arguments(radio, home);
        ProcessStartInfo psi;
        if (!string.IsNullOrWhiteSpace(appImage))
        {
            psi = new ProcessStartInfo(appImage);
        }
        else if (IsDotnetHost(processPath) && entryAssembly is not null)
        {
            psi = new ProcessStartInfo(processPath);
            psi.ArgumentList.Add(entryAssembly);
        }
        else
        {
            psi = new ProcessStartInfo(processPath);
        }
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.UseShellExecute = false;
        psi.WorkingDirectory = Path.GetDirectoryName(appImage is { Length: > 0 } ? appImage : processPath) ?? ".";
        return psi;
    }

    /// <summary>Starts <paramref name="radio"/>'s window. Returns false, after logging why, when it could not be started.</summary>
    public static bool Start(string? radio, string? home)
    {
        var process = Environment.ProcessPath;
        if (process is null)
        {
            Log.Warning("Cannot open radio {Radio}: the program's own path is unknown", radio ?? "(main)");
            return false;
        }
        try
        {
            var psi = StartInfo(radio, home, process, System.Reflection.Assembly.GetEntryAssembly()?.Location,
                Environment.GetEnvironmentVariable("APPIMAGE"));
            Process.Start(psi)?.Dispose();
            Log.Information("Opened the window for radio {Radio}", radio ?? "(main)");
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.Warning(ex, "Could not open the window for radio {Radio}", radio ?? "(main)");
            return false;
        }
    }

    private static bool IsDotnetHost(string path) =>
        Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
}
