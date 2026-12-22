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

namespace Ft8Client.Integrations.Cloudlog;

/// <summary>
/// Drains the Wavelog/Cloudlog part of the persistent upload queue (owner request 2026-11-07, from the Aurora
/// comparison). Failures stay queued: a network fault retries with the usual back-off, a wrong key or station id
/// waits an hour (and the caller pauses the whole queue), so a bad setting does not hammer the site. A contact the
/// logbook refuses for its own fields is marked failed and leaves the queue.
/// </summary>
public sealed class CloudlogUploadService(CloudlogClient client, QsoRepository qsos, UploadQueueRepository queue, IClock clock,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>Persistent queue target.</summary>
    public const string Target = "cloudlog";

    /// <summary>Wait after a refusal that retrying soon cannot fix.</summary>
    public static readonly TimeSpan PermanentRetry = TimeSpan.FromHours(1);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly Backoff _backoff = Backoff.Network();
    private DateTime _lastRequest = DateTime.MinValue;

    /// <summary>Visible service status after the last run.</summary>
    public ServiceStatus Status { get; private set; } = ServiceStatus.Off("Wavelog/Cloudlog not set up");

    /// <summary>
    /// The refusal of the key, station id or address in the last <see cref="ProcessDueAsync"/> pass; null when there was
    /// none. Every contact would get the same answer, so the caller leaves the uploads alone until the setting changes.
    /// </summary>
    public CloudlogUploadResult? SettingsRefusal { get; private set; }

    /// <summary>
    /// Uploads the due contacts of this profile and callsign, one a second. A contact the logbook refuses for its own
    /// fields is marked failed and the next one goes; any other failure stops the pass.
    /// </summary>
    public async Task<int> ProcessDueAsync(string profileId, string callsign, Uri site, string key, string stationId, CancellationToken ct)
    {
        var done = 0;
        SettingsRefusal = null;
        foreach (var item in queue.All().Where(i => i.Target == Target && i.NextTryUtc <= clock.UtcNow))
        {
            ct.ThrowIfCancellationRequested();
            var q = qsos.Get(item.QsoId);
            if (q is null) { queue.Remove(item.Id); continue; }
            if (q.ProfileId != profileId || !string.Equals(q.StationCallsign, callsign, StringComparison.OrdinalIgnoreCase)) continue;
            var wait = _lastRequest + TimeSpan.FromSeconds(1) - clock.UtcNow;
            if (wait > TimeSpan.Zero) await _delay(wait, ct).ConfigureAwait(false);
            _lastRequest = clock.UtcNow;
            var result = await client.UploadAsync(site, key, stationId, AdifMapper.ToAdif(q), ct).ConfigureAwait(false);
            if (result.Accepted)
            {
                queue.Remove(item.Id);
                qsos.SetWavelogUploadState(q.Id, UploadState.Uploaded, null);
                Status = new(ServiceHealth.Ok, $"Uploaded {q.Call} to {site.Host}", clock.UtcNow);
                done++;
                continue;
            }
            if (result.Rejected)
            {
                // The logbook's import refused this record (bad date, band, callsign...). Sending it again cannot help,
                // and before 2026-12-22 it was retried every 5 minutes for good. The reason stays on the log row.
                queue.Remove(item.Id);
                qsos.SetWavelogUploadState(q.Id, UploadState.Failed, result.Error ?? "Refused");
                Status = new(ServiceHealth.Ok, $"{q.Call}: {result.Error}", clock.UtcNow);
                continue;
            }
            if (result.Permanent) SettingsRefusal = result;
            var retryIn = result.Permanent ? PermanentRetry : _backoff.DelayFor(item.Attempts + 1);
            if (result.RetryAfter is { } asked && asked > retryIn) retryIn = asked;
            var next = clock.UtcNow + retryIn;
            queue.Retry(item.Id, result.Error ?? "Upload failed", next);
            qsos.SetWavelogUploadState(q.Id, UploadState.Queued, result.Error ?? "Upload failed");
            Status = new(result.Permanent ? ServiceHealth.Down : ServiceHealth.Degraded, result.Error ?? "Waiting to retry", clock.UtcNow);
            break;
        }
        return done;
    }
}
