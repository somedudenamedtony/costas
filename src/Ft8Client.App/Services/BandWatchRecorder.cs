// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Log;

namespace Ft8Client.App.Services;

/// <summary>
/// Records each decoded receive slot in band_watch, so "when to look" can tell "not heard" from "not listening". Only real
/// receive counts: a recorder made for simulation or replay records nothing. Saves go through <c>post</c> (the band
/// statistics queue), so a busy database never delays the decode.
/// </summary>
public sealed class BandWatchRecorder
{
    private readonly BandWatchRepository _repository;
    private readonly bool _realReceive;
    private readonly Action<Action> _post;

    /// <summary>Creates the recorder.</summary>
    /// <param name="repository">Where the hours are kept.</param>
    /// <param name="realReceive">False in simulation and replay: nothing is recorded.</param>
    /// <param name="post">Runs a save off the decode thread.</param>
    public BandWatchRecorder(BandWatchRepository repository, bool realReceive, Action<Action> post)
    {
        _repository = repository;
        _realReceive = realReceive;
        _post = post;
    }

    /// <summary>Counts one decoded receive slot on <paramref name="band"/>, whatever it decoded.</summary>
    /// <param name="slotStartUtc">When the slot started, UTC.</param>
    /// <param name="band">ADIF band the radio was on.</param>
    /// <param name="mode">Mode name ("FT8").</param>
    public void OnSlotDecoded(DateTime slotStartUtc, string band, string mode)
    {
        if (!_realReceive || string.IsNullOrWhiteSpace(band)) return;
        _post(() => _repository.AddSlot(slotStartUtc, band, mode));
    }

    /// <summary>Deletes hours older than the retention; call once at start-up, off the UI thread.</summary>
    /// <param name="nowUtc">Now.</param>
    public void Prune(DateTime nowUtc) => _post(() => _repository.Prune(nowUtc));
}
