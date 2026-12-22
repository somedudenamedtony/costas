// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data.Adif;
using Ft8Client.Data.Log;

namespace Ft8Client.Integrations.Eqsl;

/// <summary>Drains eQSL's persistent queue, leaving failures due for a later retry.</summary>
public sealed class EqslUploadService(EqslClient client, QsoRepository qsos, UploadQueueRepository queue, IClock clock,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>Persistent queue target.</summary>
    public const string Target = "eqsl";
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly Backoff _backoff = Backoff.Network();
    private DateTime _lastRequest = DateTime.MinValue;

    /// <summary>Visible service status.</summary>
    public ServiceStatus Status { get; private set; } = ServiceStatus.Off("eQSL not set up");

    /// <summary>The refusal of the account in the last <see cref="ProcessDueAsync"/> pass; null when eQSL refused no login.</summary>
    public EqslUploadResult? LoginRefusal { get; private set; }

    /// <summary>
    /// Processes only contacts belonging to this profile and callsign. Stops at the first failure; when eQSL refused the
    /// login, <see cref="LoginRefusal"/> says so and the contact stays queued.
    /// </summary>
    public async Task<int> ProcessDueAsync(string profileId, string callsign, string user, string password, string nickname, CancellationToken ct)
    {
        var done = 0;
        LoginRefusal = null;
        // Filter before limiting so another profile cannot starve the active station's queue.
        foreach (var item in queue.All().Where(i => i.Target == Target && i.NextTryUtc <= clock.UtcNow))
        {
            ct.ThrowIfCancellationRequested();
            var q = qsos.Get(item.QsoId);
            if (q is null) { queue.Remove(item.Id); continue; }
            if (q.ProfileId != profileId || !string.Equals(q.StationCallsign, callsign, StringComparison.OrdinalIgnoreCase)) continue;
            var wait = _lastRequest + TimeSpan.FromSeconds(1) - clock.UtcNow;
            if (wait > TimeSpan.Zero) await _delay(wait, ct).ConfigureAwait(false);
            _lastRequest = clock.UtcNow;
            var result = await client.UploadAsync(user, password, nickname, AdifMapper.ToAdif(q), ct).ConfigureAwait(false);
            if (result.Accepted)
            {
                qsos.SetEqslUploadState(q.Id, UploadState.Uploaded, null);
                queue.Remove(item.Id);
                Status = new(ServiceHealth.Ok, "Uploaded to eQSL", clock.UtcNow);
                done++;
            }
            else if (result.Permanent)
            {
                // eQSL turned down this record (bad date, call, mode or band). Sending it again cannot succeed, and keeping
                // it queued held the eQSL light on "waiting to retry" for good. The reason stays on the log row.
                qsos.SetEqslUploadState(q.Id, UploadState.Failed, result.Error);
                queue.Remove(item.Id);
                Status = new(ServiceHealth.Ok, $"{q.Call}: {result.Error}", clock.UtcNow);
            }
            else if (result.LoginRefused)
            {
                // Every contact would get the same answer: keep this one queued and stop; the caller pauses the account.
                LoginRefusal = result;
                qsos.SetEqslUploadState(q.Id, UploadState.Queued, result.Error);
                queue.Retry(item.Id, result.Error ?? "eQSL refused the login", clock.UtcNow + _backoff.DelayFor(item.Attempts + 1));
                Status = new(ServiceHealth.Down, result.Error ?? "eQSL refused the login", clock.UtcNow);
                break;
            }
            else
            {
                qsos.SetEqslUploadState(q.Id, UploadState.Queued, result.Error);
                queue.Retry(item.Id, result.Error ?? "eQSL upload failed", clock.UtcNow + _backoff.DelayFor(item.Attempts + 1));
                Status = new(ServiceHealth.Degraded, result.Error ?? "eQSL waiting to retry", clock.UtcNow);
                break;
            }
        }
        return done;
    }
}
