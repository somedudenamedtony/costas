// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.App.Services;

/// <summary>
/// Keeps a second copy of Costas from running on the same data folder, where it would fight the first for the radio's
/// COM port, the audio devices and the log database (evaluation B13). The first copy holds <c>costas.lock</c> open
/// with no sharing (an exclusive lock on Linux too); a second copy that cannot open it asks the first to come to the
/// front, by touching <c>costas.show</c>, and exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>The lock file's name in the data folder.</summary>
    public const string LockFileName = "costas.lock";

    /// <summary>The file a second copy touches to bring the first to the front.</summary>
    public const string ShowFileName = "costas.show";

    /// <summary>
    /// The file another radio window writes, holding a request id, to ask this copy to close so Costas can update (the
    /// updater replaces the program files every copy runs from).
    /// </summary>
    public const string QuitFileName = "costas.quit";

    /// <summary>This copy's answer to a <see cref="QuitFileName"/> request: the request id, a space, then "closing" or "busy".</summary>
    public const string QuitReplyFileName = "costas.quit-reply";

    /// <summary>The answer word for a copy that is closing.</summary>
    public const string Closing = "closing";

    /// <summary>The answer word for a copy that stays open because it is on the air.</summary>
    public const string Busy = "busy";

    private readonly FileStream _lock;
    private readonly FileSystemWatcher? _watcher;

    private readonly string _root;

    private SingleInstance(FileStream lockFile, string root)
    {
        _lock = lockFile;
        _root = root;
        // A request left from a copy that ran before must not close this one.
        TryDelete(Path.Combine(root, QuitFileName));
        TryDelete(Path.Combine(root, QuitReplyFileName));
        try
        {
            _watcher = new FileSystemWatcher(root, "costas.*") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime };
            _watcher.Changed += (_, e) => OnFile(e.Name);
            _watcher.Created += (_, e) => OnFile(e.Name);
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException)
        {
            // Bringing the window forward is a courtesy; the lock is what matters.
            _watcher = null;
        }
    }

    /// <summary>Raised (on a thread-pool thread) when another copy was started and asks this one to come forward.</summary>
    public event Action? ShowRequested;

    /// <summary>
    /// Raised (on a thread-pool thread, perhaps more than once for one request) when another radio window asks this one
    /// to close so Costas can update. The argument is the request id to give <see cref="AnswerQuit"/>.
    /// </summary>
    public event Action<string>? QuitRequested;

    /// <summary>The folder this copy holds.</summary>
    public string Root => _root;

    /// <summary>Answers quit request <paramref name="id"/>: this copy is closing, or it stays open because it is on the air.</summary>
    public void AnswerQuit(string id, bool closing)
    {
        try
        {
            File.WriteAllText(Path.Combine(_root, QuitReplyFileName), $"{id} {(closing ? Closing : Busy)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The asking window gives up waiting and says this one did not close.
        }
    }

    /// <summary>Asks the copy holding <paramref name="root"/> to come to the front.</summary>
    public static void AskToShow(string root)
    {
        try
        {
            File.WriteAllText(Path.Combine(root, ShowFileName), DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // That window simply stays where it is.
        }
    }

    /// <summary>True when a copy of Costas holds <paramref name="root"/> now.</summary>
    public static bool IsHeld(string root)
    {
        var file = Path.Combine(root, LockFileName);
        if (!File.Exists(file)) return false;
        try
        {
            using var f = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private void OnFile(string? name)
    {
        if (string.Equals(name, ShowFileName, StringComparison.OrdinalIgnoreCase)) ShowRequested?.Invoke();
        else if (string.Equals(name, QuitFileName, StringComparison.OrdinalIgnoreCase) && ReadQuitId(_root) is { } id) QuitRequested?.Invoke(id);
    }

    // The writer may still hold the file for a moment; the next change event reads it again.
    private static string? ReadQuitId(string root)
    {
        try
        {
            var id = File.ReadAllText(Path.Combine(root, QuitFileName)).Trim();
            return id.Length is > 0 and <= 64 ? id : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left; the next request overwrites it.
        }
    }

    /// <summary>
    /// Takes the lock for <paramref name="root"/>. Returns null when another copy holds it, after asking that copy to
    /// come to the front.
    /// </summary>
    public static SingleInstance? TryAcquire(string root)
    {
        Directory.CreateDirectory(root);
        try
        {
            var f = new FileStream(Path.Combine(root, LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new SingleInstance(f, root);
        }
        catch (IOException)
        {
            AskToShow(root);
            return null;
        }
    }

    /// <summary>Releases the lock, so the next copy (after an update, say) can start.</summary>
    public void Dispose()
    {
        _watcher?.Dispose();
        _lock.Dispose();
    }
}
