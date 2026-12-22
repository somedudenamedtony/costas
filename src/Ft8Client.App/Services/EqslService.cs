// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Security.Cryptography;
using System.Text;
using Ft8Client.App.Engine;
using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data.Log;
using Ft8Client.Data.Secrets;
using Ft8Client.Integrations.Eqsl;
using Ft8Client.Integrations.Net;
using Ft8Client.App.Localization;
using Serilog;

namespace Ft8Client.App.Services;

/// <summary>
/// Optional eQSL uploads and inbox sync; simulation never reaches the remote service. <paramref name="handler"/> replaces
/// the network (tests).
/// </summary>
public sealed class EqslService(Session session, AppSettingsAccessor settings, ISecretStore secrets,
    QsoRepository qsos, UploadQueueRepository queue, EqslInboxRepository inbox, SyncStateRepository state, IClock clock, bool uploadsAllowed,
    HttpMessageHandler? handler = null) : IAsyncDisposable
{
    /// <summary>
    /// After eQSL refuses the login (username, password or QTH nickname), the background inbox sync and uploads leave that
    /// login alone for this long. Changed login details, or Sync eQSL now in Settings, end the pause sooner. Without it a
    /// refused login was asked again every 5 minutes, and each queued contact once more, for as long as Costas stayed open.
    /// </summary>
    internal static readonly TimeSpan RefusedLoginPause = TimeSpan.FromHours(6);

    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly Dictionary<string, DateTime> _nextSync = [];
    private readonly Lock _refusedGate = new();
    // Hash of the login eQSL last refused (in memory only), and until when the background work leaves it alone.
    private (string Login, DateTime RetryUtc)? _refused;
    private Task? _loop;

    /// <summary>Raised after a sync confirms local contacts.</summary>
    public event Action? LogChanged;

    /// <summary>Starts the background worker.</summary>
    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

    /// <summary>
    /// Reads the inbox now using supplied credentials, allowing Settings to test before saving. The operator asked, so a
    /// login eQSL refused earlier is tried again.
    /// </summary>
    public Task<string> SyncNowAsync(string user, string password, string nickname, CancellationToken ct) =>
        SyncAsync(user, password, nickname, fromLoop: false, ct);

    /// <summary>True while the background work leaves this login alone after eQSL refused it.</summary>
    internal bool LoginPaused(string user, string password, string nickname)
    {
        var login = Fingerprint(user, password, nickname);
        lock (_refusedGate) return _refused is { } r && r.Login == login && clock.UtcNow < r.RetryUtc;
    }

    private async Task<string> SyncAsync(string user, string password, string nickname, bool fromLoop, CancellationToken ct)
    {
        if (!uploadsAllowed) return Loc.T("eQSL sync is off in simulation.");
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(password)) return Loc.T("Enter your eQSL username and password first.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        if (!await _syncLock.WaitAsync(0, linked.Token).ConfigureAwait(false)) return Loc.T("An eQSL sync is already running.");
        var profile = settings.Current.Profile;
        try
        {
            var (http, owned) = Client(profile.Callsign);
            using (owned)
            using (http)
            {
                var result = await new EqslSyncService(new EqslClient(http), qsos, inbox, state, clock)
                    .SyncAsync(profile.Id, profile.Callsign, user, password, nickname, linked.Token).ConfigureAwait(false);
                session.ReportIntegrationOperation(ServiceNames.Eqsl, "sync", "ok");
                Unpause(user, password, nickname);
                var message = Loc.F("eQSL: {0} inbox cards, {1} newly confirmed, {2} unmatched.", result.Fetched, result.Confirmed, result.Unmatched);
                session.SetService(ServiceNames.Eqsl, new(ServiceHealth.Ok, message, clock.UtcNow));
                lock (_nextSync) _nextSync[profile.Id] = clock.UtcNow.AddHours(1);
                if (result.Confirmed > 0) LogChanged?.Invoke();
                return message;
            }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { throw; }
        catch (EqslException ex) when (ex.LoginRefused)
        {
            session.ReportIntegrationOperation(ServiceNames.Eqsl, "sync", "auth");
            session.SetService(ServiceNames.Eqsl, new(ServiceHealth.Down, ex.Message, clock.UtcNow));
            var until = Pause(user, password, nickname, ex.Message, fromLoop ? "inbox sync" : "Settings sync");
            lock (_nextSync) _nextSync[profile.Id] = until;
            return ex.Message;
        }
        catch (Exception ex)
        {
            session.ReportIntegrationOperation(ServiceNames.Eqsl, "sync", "failed");
            // EqslException messages quote what eQSL said with credentials blanked; other exceptions may carry form data.
            var message = ex is EqslException ? ex.Message : Loc.T("eQSL inbox sync failed; check the login, QTH nickname and connection. Waiting to retry.");
            session.SetService(ServiceNames.Eqsl, new(ServiceHealth.Degraded, message, clock.UtcNow));
            lock (_nextSync) _nextSync[profile.Id] = clock.UtcNow.AddMinutes(5);
            return message;
        }
        finally { _syncLock.Release(); }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await RunOnceAsync(ct).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    /// <summary>One pass of the background worker: the inbox when due, then the due uploads.</summary>
    internal async Task RunOnceAsync(CancellationToken ct)
    {
        var profile = settings.Current.Profile;
        var user = secrets.Get(SecretNames.EqslUsername(profile.Id));
        var password = secrets.Get(SecretNames.EqslPassword(profile.Id));
        if (!uploadsAllowed || (!profile.Eqsl.UploadOnComplete && !profile.Eqsl.SyncEnabled))
            session.SetService(ServiceNames.Eqsl, ServiceStatus.Off(uploadsAllowed ? Loc.T("eQSL off") : Loc.T("eQSL off in simulation")));
        else if (string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(password))
            session.SetService(ServiceNames.Eqsl, new(ServiceHealth.Down, Loc.T("Set your eQSL username and password in Settings"), clock.UtcNow));
        else if (LoginPaused(user, password, profile.Eqsl.QthNickname))
        {
            // eQSL refused this login: nothing is sent until it changes or the pause ends. The indicator still says why.
        }
        else
        {
            try
            {
                if (profile.Eqsl.SyncEnabled)
                {
                    DateTime next;
                    lock (_nextSync) next = _nextSync.GetValueOrDefault(profile.Id, (state.Get(profile.Id, "eqsl").LastSyncUtc ?? DateTime.MinValue).AddHours(1));
                    if (clock.UtcNow >= next) await SyncAsync(user, password, profile.Eqsl.QthNickname, fromLoop: true, ct).ConfigureAwait(false);
                }
                if (profile.Eqsl.UploadOnComplete && !LoginPaused(user, password, profile.Eqsl.QthNickname))
                {
                    var (http, owned) = Client(profile.Callsign);
                    using (owned)
                    using (http)
                    {
                        var worker = new EqslUploadService(new EqslClient(http), qsos, queue, clock);
                        var sent = await worker.ProcessDueAsync(profile.Id, profile.Callsign, user, password, profile.Eqsl.QthNickname, ct).ConfigureAwait(false);
                        if (worker.LoginRefusal is { } refused)
                        {
                            session.ReportIntegrationOperation(ServiceNames.Eqsl, "upload", "auth");
                            Pause(user, password, profile.Eqsl.QthNickname, refused.Error ?? "eQSL refused the login", "upload");
                        }
                        else if (sent > 0) Unpause(user, password, profile.Eqsl.QthNickname);
                        if (worker.Status.Health != ServiceHealth.Off) session.SetService(ServiceNames.Eqsl, worker.Status);
                        else if (queue.All().Any(i => i.Target == EqslUploadService.Target && qsos.Get(i.QsoId)?.ProfileId == profile.Id))
                            session.SetService(ServiceNames.Eqsl, new(ServiceHealth.Degraded, Loc.T("eQSL waiting to retry"), clock.UtcNow));
                        else if (!profile.Eqsl.SyncEnabled) session.SetService(ServiceNames.Eqsl, new(ServiceHealth.Ok, Loc.T("eQSL ready"), clock.UtcNow));
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                // Never log a request or exception containing credential-bearing ADIF or form data.
                session.SetService(ServiceNames.Eqsl, new(ServiceHealth.Degraded, Loc.T("eQSL failed; waiting to retry"), clock.UtcNow));
            }
        }
    }

    // Leaves this login alone for RefusedLoginPause and returns when that ends. Logged once per login, not on every
    // refusal; the message is eQSL's sentence with the credentials already blanked.
    private DateTime Pause(string user, string password, string nickname, string message, string where)
    {
        var login = Fingerprint(user, password, nickname);
        var until = clock.UtcNow + RefusedLoginPause;
        bool first;
        lock (_refusedGate)
        {
            first = _refused is not { } r || r.Login != login;
            _refused = (login, until);
        }
        if (first) Log.Warning("eQSL refused the login ({Where}); uploads and inbox sync paused until the login changes: {Message}", where, message);
        else Log.Information("eQSL still refuses the login ({Where}): {Message}", where, message);
        return until;
    }

    private void Unpause(string user, string password, string nickname)
    {
        var login = Fingerprint(user, password, nickname);
        lock (_refusedGate)
        {
            if (_refused is { } r && r.Login == login) _refused = null;
        }
    }

    // Only a hash of the login is kept, so the pause never holds the password.
    private static string Fingerprint(string user, string password, string nickname) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user.Trim().ToUpperInvariant() + "\0" + password + "\0" + nickname.Trim())));

    // eQSL is never followed through a redirect (a login page would read as an answer); a test handler is used as given.
    private (HttpClient Http, HttpMessageHandler? Owned) Client(string callsign)
    {
        var owned = handler is null ? new HttpClientHandler { AllowAutoRedirect = false } : null;
        return (HttpFactory.Create(callsign, handler ?? owned), owned);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_loop is not null) await _loop.ConfigureAwait(false);
        // Wait for a manual Settings sync too, before the host's databases are released.
        await _syncLock.WaitAsync().ConfigureAwait(false);
        _syncLock.Release();
        _cts.Dispose();
    }
}
