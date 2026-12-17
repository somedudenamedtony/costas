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
using Ft8Client.Data.Settings;

namespace Ft8Client.Integrations.ClubLog;

/// <summary>Drains the persistent Club Log queue in bounded QSO batches, respecting server refusals and cooldowns.</summary>
public sealed class ClubLogUploadService(ClubLogRealtimeClient client, QsoRepository qsos, UploadQueueRepository queue, IClock clock,
    Func<TimeSpan, CancellationToken, Task>? delay = null, IClubLogStopStore? stops = null)
{
    public const string Target = "clublog";
    public static readonly TimeSpan Spacing = TimeSpan.FromSeconds(2);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly Backoff _backoff = new(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(15));
    private readonly IClubLogStopStore _stops = stops ?? new MemoryClubLogStopStore();
    private readonly Dictionary<string, string> _refusedTokens = new(StringComparer.Ordinal);
    private DateTime _lastRequest = DateTime.MinValue;

    public ServiceStatus Status { get; private set; } = ServiceStatus.Off("Club Log not set up");
    public bool Stopped { get; private set; }

    /// <summary>Sends due contacts of the active profile and station callsign only.</summary>
    public async Task<int> ProcessDueAsync(string profileId, string callsign, string token, CancellationToken ct)
    {
        // Only in memory. The persistent stop contains no token or token-derived value.
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        if (_stops.Load(profileId) is { } stop)
        {
            var changed = _refusedTokens.TryGetValue(profileId, out var previous) && previous != fingerprint;
            if (stop.RetryAfterUtc is { } until ? clock.UtcNow < until : stop.Covers(callsign) && !changed)
            {
                Stopped = true;
                Status = new(stop.RetryAfterUtc is null ? ServiceHealth.Down : ServiceHealth.Degraded, Describe(stop), clock.UtcNow);
                return 0;
            }
            _stops.Save(profileId, null);
            Status = new(ServiceHealth.Ok, "Club Log ready", clock.UtcNow);
        }
        Stopped = false;
        _refusedTokens.Remove(profileId);

        var due = new List<(UploadQueueItem Item, QsoRecord Qso)>();
        foreach (var item in queue.All().Where(i => i.Target == Target && i.NextTryUtc <= clock.UtcNow))
        {
            var q = qsos.Get(item.QsoId);
            if (q is null) { queue.Remove(item.Id); continue; }
            if (q.ProfileId == profileId && string.Equals(q.StationCallsign, callsign, StringComparison.OrdinalIgnoreCase))
                due.Add((item, q));
        }

        var done = 0;
        var rejected = false;
        foreach (var batch in due.Chunk(ClubLogRealtimeClient.BatchLimit))
        {
            ct.ThrowIfCancellationRequested();
            var wait = _lastRequest + Spacing - clock.UtcNow;
            if (wait > TimeSpan.Zero) await _delay(wait, ct).ConfigureAwait(false);
            _lastRequest = clock.UtcNow;
            var results = await client.UploadAsync(token, callsign, batch.Select(x => AdifMapper.ToAdif(x.Qso)).ToArray(), ct).ConfigureAwait(false);
            var halt = false;
            for (var i = 0; i < batch.Length; i++)
            {
                var (item, q) = batch[i];
                var result = results[i];
                switch (result.Outcome)
                {
                    case ClubLogOutcome.Stored:
                        qsos.SetClubLogQsoId(q.Id, result.QsoId!.Value);
                        queue.Remove(item.Id);
                        if (!halt && !rejected) Status = new(ServiceHealth.Ok, $"Uploaded {q.Call} to Club Log", clock.UtcNow);
                        done++;
                        break;
                    case ClubLogOutcome.Rejected:
                        // Only the failed upload is removed; the original QSO always stays in the local log.
                        queue.Remove(item.Id);
                        rejected = true;
                        if (!halt) Status = new(ServiceHealth.Degraded, $"{q.Call}: {result.Message}", clock.UtcNow);
                        break;
                    case ClubLogOutcome.Stop:
                        if (!Stopped)
                        {
                            _refusedTokens[profileId] = fingerprint;
                            Stopped = true;
                            var refused = new ClubLogStop { Callsign = callsign, StoppedUtc = clock.UtcNow, Reason = result.Message };
                            _stops.Save(profileId, refused);
                            Status = new(ServiceHealth.Down, Describe(refused), clock.UtcNow);
                        }
                        halt = true;
                        break;
                    default:
                        if (result.RetryAfter is { } retry)
                        {
                            var until = clock.UtcNow + retry;
                            if (!Stopped)
                            {
                                var cooldown = new ClubLogStop { Callsign = callsign, StoppedUtc = clock.UtcNow,
                                    Reason = result.Message, RetryAfterUtc = until };
                                _stops.Save(profileId, cooldown);
                                Stopped = true;
                                Status = new(ServiceHealth.Degraded, Describe(cooldown), clock.UtcNow);
                            }
                            queue.Retry(item.Id, result.Message, until);
                        }
                        else
                        {
                            queue.Retry(item.Id, result.Message, clock.UtcNow + _backoff.DelayFor(item.Attempts + 1));
                            if (!Stopped) Status = new(ServiceHealth.Degraded, result.Message, clock.UtcNow);
                        }
                        halt = true;
                        break;
                }
            }
            // Process all results from this batch (including successes after a rejected item), but no further request
            // after a refusal, a rate limit or an uncertain result.
            if (halt) break;
        }
        return done;
    }

    public static string Describe(ClubLogStop stop) => stop.RetryAfterUtc is { } until
        ? FormattableString.Invariant($"Club Log rate limit: uploads wait until {until:yyyy-MM-dd HH:mm:ss} UTC.")
        : FormattableString.Invariant($"Club Log stopped uploads at {stop.StoppedUtc:yyyy-MM-dd HH:mm} UTC ({stop.Reason}). Fix the token or callsign, or resume uploads, in Settings.");
}
