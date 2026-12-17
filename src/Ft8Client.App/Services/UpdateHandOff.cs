// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Localization;
using Ft8Client.Data.Radios;
using Serilog;

namespace Ft8Client.App.Services;

/// <summary>
/// Before Costas updates, every other radio window must close: the updater replaces the program files they all run
/// from, and it would otherwise kill them, rigctld included, perhaps with a radio still keyed. Each window is asked to
/// close; one that is on the air says so and stays open, and the update waits. The windows that closed are opened again
/// once Costas has updated (<see cref="RadioReopenList"/>), or at once when the update does not go ahead.
/// </summary>
public sealed class UpdateHandOff
{
    /// <summary>How long a window gets to close (stopping rigctld and jt9, saving its log) before the update gives up.</summary>
    public static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(100);

    private readonly RadioFolders _folders;
    private readonly string _ownRoot;
    private readonly TimeProvider _time;
    private readonly Action<string?> _open;
    private readonly TimeSpan _wait;
    private readonly List<string?> _closed = [];

    /// <summary>Hands off from the window whose data folder is <paramref name="ownRoot"/>; <paramref name="open"/> opens a radio's window.</summary>
    public UpdateHandOff(RadioFolders folders, string ownRoot, TimeProvider time, Action<string?> open, TimeSpan? wait = null)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(open);
        _folders = folders;
        _ownRoot = Path.GetFullPath(ownRoot);
        _time = time;
        _open = open;
        _wait = wait ?? DefaultWait;
    }

    /// <summary>The radios (null: the main radio) whose windows closed for this update.</summary>
    public IReadOnlyList<string?> Closed => _closed;

    /// <summary>
    /// Asks every other open radio window to close and waits for them. Returns null when none is left open, or why the
    /// update cannot go ahead (a window on the air, or one that did not close); the windows that did close are then
    /// opened again.
    /// </summary>
    public async Task<string?> CloseOthersAsync(CancellationToken ct = default)
    {
        _closed.Clear();
        var others = Others().Where(o => SingleInstance.IsHeld(o.Root)).ToList();
        if (others.Count == 0) return null;
        Log.Information("Asking {Count} other radio windows to close for the update", others.Count);
        var answers = await Task.WhenAll(others.Select(o => CloseAsync(o.Radio, o.Root, ct))).ConfigureAwait(false);
        _closed.AddRange(answers.Where(a => a.State == CloseState.Closed).Select(a => a.Radio));
        var busy = answers.FirstOrDefault(a => a.State == CloseState.Busy);
        var stuck = answers.FirstOrDefault(a => a.State == CloseState.NoAnswer);
        if (busy is null && stuck is null) return null;
        Undo();
        return busy is not null
            ? Loc.F("The Costas window for {0} is on the air. Finish there, then press Update again.", Describe(busy.Radio))
            : Loc.F("The Costas window for {0} did not close. Close it, then press Update again.", Describe(stuck!.Radio));
    }

    /// <summary>Keeps the windows that closed so the updated Costas opens them again.</summary>
    public void SaveReopenList() => RadioReopenList.Save(_folders.BaseRoot, _closed, _time.GetUtcNow().UtcDateTime);

    /// <summary>The update is not going ahead: opens the windows that closed for it again, now.</summary>
    public void Undo()
    {
        foreach (var r in _closed) _open(r);
        _closed.Clear();
        RadioReopenList.Save(_folders.BaseRoot, [], _time.GetUtcNow().UtcDateTime);
    }

    /// <summary>"the main radio" or "radio 9700".</summary>
    public static string Describe(string? radio) => radio is null ? Loc.T("the main radio") : Loc.F("radio {0}", radio);

    private IEnumerable<(string? Radio, string Root)> Others()
    {
        var all = _folders.List().Select(r => ((string?)r, _folders.RootFor(r))).Prepend((null, _folders.BaseRoot));
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return all.Where(o => !string.Equals(Path.GetFullPath(o.Item2), _ownRoot, cmp));
    }

    private async Task<Answer> CloseAsync(string? radio, string root, CancellationToken ct)
    {
        var id = Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(Path.Combine(root, SingleInstance.QuitFileName), id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not ask radio {Radio} to close", radio ?? "(main)");
            return new Answer(radio, CloseState.NoAnswer);
        }
        var deadline = _time.GetUtcNow() + _wait;
        while (true)
        {
            if (!SingleInstance.IsHeld(root)) return new Answer(radio, CloseState.Closed);
            if (Reply(root, id) == SingleInstance.Busy)
            {
                Log.Information("Radio {Radio} is on the air and stays open; the update waits", radio ?? "(main)");
                return new Answer(radio, CloseState.Busy);
            }
            if (_time.GetUtcNow() >= deadline)
            {
                Log.Warning("Radio {Radio} did not close within {Wait}", radio ?? "(main)", _wait);
                return new Answer(radio, CloseState.NoAnswer);
            }
            await Task.Delay(Poll, _time, ct).ConfigureAwait(false);
        }
    }

    private static string? Reply(string root, string id)
    {
        try
        {
            var parts = File.ReadAllText(Path.Combine(root, SingleInstance.QuitReplyFileName)).Trim().Split(' ');
            return parts.Length == 2 && parts[0] == id ? parts[1] : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private enum CloseState
    {
        Closed,
        Busy,
        NoAnswer,
    }

    private sealed record Answer(string? Radio, CloseState State);
}
