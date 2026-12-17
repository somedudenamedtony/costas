// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core;

namespace Ft8Client.App.Services;

/// <summary>In-memory activity counters for a reporting window. Only coarse totals leave the app.</summary>
public sealed class OperatingUsageStats
{
    private readonly object _gate = new();
    private readonly HashSet<long> _operatorMinutes = [];
    private double _receivedSeconds;
    private int _transmissions;
    private int _contacts;

    /// <summary>Count a minute only once, even if it contains many desktop/remote interactions.</summary>
    public void Operator(DateTime now)
    {
        lock (_gate)
            if (_operatorMinutes.Count < 1440) _operatorMinutes.Add(now.Ticks / TimeSpan.TicksPerMinute);
    }

    /// <summary>Time represented by a successfully completed receive slot, even if the band was quiet.</summary>
    public void Received(Mode mode)
    {
        if (!ModeInfo.IsSlotted(mode)) return;
        lock (_gate) _receivedSeconds = Math.Min(86400, _receivedSeconds + ModeInfo.SlotLength(mode).TotalSeconds);
    }

    /// <summary>A transmission actually started.</summary>
    public void Transmitted()
    {
        lock (_gate) _transmissions = Math.Min(1000, _transmissions + 1);
    }

    /// <summary>A contact reached the local log.</summary>
    public void Logged()
    {
        lock (_gate) _contacts = Math.Min(100, _contacts + 1);
    }

    /// <summary>Returns coarse facts about this window and resets it atomically.</summary>
    public Dictionary<string, object> Reset()
    {
        lock (_gate)
        {
            var result = new Dictionary<string, object>
            {
                ["interaction_minutes"] = UsageEvents.Capped(_operatorMinutes.Count, 1440),
                ["receive_slot_time"] = UsageEvents.RunLength(TimeSpan.FromSeconds(_receivedSeconds)),
                ["tx_starts"] = _transmissions,
                ["contacts"] = _contacts,
            };
            _operatorMinutes.Clear();
            _receivedSeconds = 0;
            _transmissions = 0;
            _contacts = 0;
            return result;
        }
    }
}
