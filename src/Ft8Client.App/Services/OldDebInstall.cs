// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Diagnostics;
using System.Text;
using Serilog;
using Ft8Client.App.Localization;

namespace Ft8Client.App.Services;

/// <summary>
/// The Costas .deb package (in /opt/costas), still installed beside an AppImage or tarball copy. It never updates itself,
/// and its <c>costas</c> command (and, on desktops that do not take the AppImage's own menu entry, its menu entry) keep
/// opening that old version. Removing it needs the administrator's password, so Costas only offers it: <c>pkexec dpkg -r
/// costas</c> shows the desktop's password prompt. Owner request 2026-12-22, after a Debian user found old copies stacked
/// up while following development builds.
/// </summary>
public sealed class OldDebInstall : IOldInstall
{
    /// <summary>The Debian package's name (packaging/linux/control); every release and development build uses it.</summary>
    public const string PackageName = "costas";

    /// <summary>Where the package puts Costas (scripts/build-linux.sh).</summary>
    public const string Folder = "/opt/costas";

    /// <summary>What to type in a terminal when the password prompt cannot remove it.</summary>
    public const string TerminalCommand = "sudo apt remove costas";

    // pkexec's exit code when the password prompt was dismissed or the user is not allowed.
    private const int Dismissed = 126;

    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(10);

    // The operator may take a while to type the password.
    private static readonly TimeSpan RemoveTimeout = TimeSpan.FromMinutes(5);

    private readonly CommandRun _run;

    /// <summary>Runs a program with its arguments and a time limit; null when it could not be started or did not finish.</summary>
    public delegate Task<CommandResult?> CommandRun(string file, IReadOnlyList<string> args, TimeSpan timeout);

    /// <summary>A finished program's exit code and what it wrote to standard output.</summary>
    public sealed record CommandResult(int ExitCode, string Output);

    private OldDebInstall(string version, CommandRun run)
    {
        Version = version;
        _run = run;
    }

    /// <summary>The installed package's version ("" when dpkg did not say).</summary>
    public string Version { get; }

    /// <inheritdoc />
    public string Notice =>
        (Version.Length > 0
            ? Loc.F("An old copy of Costas ({0}) from the .deb package is still installed in {1}. ", Version, Folder)
            : Loc.F("An old copy of Costas from the .deb package is still installed in {0}. ", Folder))
        + Loc.T("It does not update itself, and the costas command still opens it.");

    /// <inheritdoc />
    public string RemoveTip => Loc.T("Removes the costas package (dpkg -r). Linux asks for your password. Your log and settings are kept.");

    /// <inheritdoc />
    public string Removing => Loc.T("Removing; Linux asks for your password…");

    /// <summary>
    /// The installed .deb, or null when there is none, dpkg is missing (not a Debian-family system) or this is not Linux.
    /// </summary>
    public static async Task<OldDebInstall?> FindAsync(CommandRun? run = null)
    {
        if (run is null && !OperatingSystem.IsLinux()) return null;
        run ??= RunAsync;
        var result = await run("dpkg-query", ["-W", "-f=${db:Status-Status}\t${Version}", PackageName], QueryTimeout).ConfigureAwait(false);
        return result is { ExitCode: 0 } && Parse(result.Output) is { } version ? new OldDebInstall(version, run) : null;
    }

    /// <summary>
    /// The version from dpkg-query's "status, tab, version" line, or null unless the package is installed. A removed
    /// package whose configuration files are left reads "config-files", and one half-removed "half-installed": neither
    /// has a program to open.
    /// </summary>
    internal static string? Parse(string output)
    {
        var line = output.Trim();
        var tab = line.IndexOf('\t', StringComparison.Ordinal);
        var status = tab < 0 ? line : line[..tab];
        if (!string.Equals(status, "installed", StringComparison.Ordinal)) return null;
        return tab < 0 ? string.Empty : line[(tab + 1)..].Trim();
    }

    /// <summary>
    /// True when <paramref name="appDir"/> (the running Costas) is not the .deb's own copy: an AppImage (mounted under
    /// /tmp) or an unpacked tarball. /opt/costas2 is not inside /opt/costas.
    /// </summary>
    public static bool IsSeparateFrom(string appDir)
    {
        var dir = appDir.TrimEnd('/') + "/";
        return !dir.StartsWith(Folder + "/", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public async Task<string?> RemoveAsync()
    {
        var result = await _run("pkexec", ["dpkg", "-r", PackageName], RemoveTimeout).ConfigureAwait(false);
        var still = await FindAsync(_run).ConfigureAwait(false);
        if (still is null)
        {
            Log.Information("Removed the old .deb install in {Folder}", Folder);
            return null;
        }
        Log.Warning("Removing the old .deb install failed: pkexec exit {Exit}", result?.ExitCode);
        return result switch
        {
            null => Loc.F("Could not ask for the password here. Remove it in a terminal: {0}", TerminalCommand),
            { ExitCode: Dismissed } => Loc.T("Not removed: the password prompt was cancelled."),
            _ => Loc.F("The old copy is still installed. Remove it in a terminal: {0}", TerminalCommand),
        };
    }

    // Runs file with args, no shell, and waits up to timeout; kills it if it takes longer.
    private static async Task<CommandResult?> RunAsync(string file, IReadOnlyList<string> args, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi);
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(timeout);
            try
            {
                await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                return null;
            }
            return new CommandResult(p.ExitCode, await output.ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.Information("Could not run {File}: {Error}", file, ex.Message);
            return null;
        }
    }

    /// <summary>The same command runner the real lookups use; tests point it at stand-in programs.</summary>
    internal static CommandRun DefaultRun => RunAsync;
}
