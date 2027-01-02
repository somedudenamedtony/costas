// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.Data.Secrets;

/// <summary>
/// Keeps what a slow credential store answered in memory, so each secret is read from it once per run. On Linux every
/// read of <see cref="SecretToolStore"/> starts a <c>secret-tool</c> process and a keyring round trip; the station list
/// asked for the QRZ login once per station on every update, and the window stalled for seconds while
/// gnome-keyring-daemon ran hot. Writes and deletes go to the store first and then update what is kept. A read the store
/// could not answer is not kept, but it is not asked again for <see cref="FailureWait"/>, so a keyring that is down is
/// not asked in a loop. A change made outside Costas (another program editing the keyring) shows after a restart.
/// </summary>
public sealed class CachingSecretStore : ISecretStore
{
    /// <summary>How long a read the store could not answer is remembered before the store is asked again.</summary>
    public static readonly TimeSpan FailureWait = TimeSpan.FromMinutes(1);

    private readonly ISecretStore _inner;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Dictionary<string, string?> _known = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _failedUntil = new(StringComparer.Ordinal);
    // Bumped by every write and delete. A read that started before one does not keep its answer, which may be older.
    private long _generation;

    /// <summary>Keeps the answers of <paramref name="inner"/>.</summary>
    public CachingSecretStore(ISecretStore inner, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public bool IsPersistent => _inner.IsPersistent;

    /// <inheritdoc />
    public string? Get(string name)
    {
        long generation;
        lock (_gate)
        {
            if (_known.TryGetValue(name, out var kept)) return kept;
            if (_failedUntil.TryGetValue(name, out var until))
            {
                if (_time.GetUtcNow() < until) return null;
                _failedUntil.Remove(name);
            }
            generation = _generation;
        }
        // Asked outside the lock: a keyring unlock prompt can hold a read for minutes, and other names must not wait.
        var answered = Read(name, out var value);
        lock (_gate)
        {
            if (generation != _generation) return value;
            if (answered) _known[name] = value;
            else _failedUntil[name] = _time.GetUtcNow() + FailureWait;
        }
        return value;
    }

    /// <inheritdoc />
    public void Set(string name, string value)
    {
        _inner.Set(name, value); // throws when the store refused it; then nothing kept changes
        lock (_gate)
        {
            _generation++;
            _known[name] = value;
            _failedUntil.Remove(name);
        }
    }

    /// <inheritdoc />
    public void Delete(string name)
    {
        try
        {
            _inner.Delete(name);
        }
        finally
        {
            // Forgotten rather than kept as missing: a delete the store did not carry out shows on the next read.
            lock (_gate)
            {
                _generation++;
                _known.Remove(name);
                _failedUntil.Remove(name);
            }
        }
    }

    private bool Read(string name, out string? value)
    {
        if (_inner is ICheckedSecretStore checkedStore) return checkedStore.TryGet(name, out value);
        value = _inner.Get(name);
        return true;
    }
}
