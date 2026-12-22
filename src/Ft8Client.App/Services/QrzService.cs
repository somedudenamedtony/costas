// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Engine;
using Ft8Client.Core.Geo;
using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data.Log;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;
using Ft8Client.Integrations.Lookup;
using Ft8Client.Integrations.Net;
using Ft8Client.Integrations.Qrz;
using Serilog;
using Ft8Client.App.Localization;

namespace Ft8Client.App.Services;

/// <summary>
/// QRZ in the background: logbook sync at start and every N minutes, the upload queue every few seconds, and callsign
/// lookups on demand. Lookups come from the free services (callook.info, HamQTH) unless the operator picked QRZ, which
/// needs a paid QRZ XML subscription. A service being unreachable never stops operating; the status shows it.
/// </summary>
public sealed class QrzService : IDisposable
{
    private readonly Session _session;
    private readonly AppSettingsAccessor _settings;
    private readonly ISecretStore _secrets;
    private readonly QsoRepository _qsos;
    private readonly UploadQueueRepository _queue;
    private readonly SyncStateRepository _sync;
    private readonly CallsignCacheRepository _cache;
    private readonly CountryFile _countries;
    private readonly IClock _clock;
    private readonly HttpMessageHandler? _handler;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly SemaphoreSlim _lookupWake = new(0, 1);
    private readonly LookupQueue _lookups = new();
    private HttpClient _http;
    private string _agentCall = string.Empty;
    private QrzXmlClient? _xml;
    private (string User, string Password, HttpClient Http)? _xmlFor;
    private HamQthClient? _hamQth;
    private (string User, string Secret, HttpClient Http)? _hamQthFor;
    private readonly CombinedServiceStatus _status = new();
    private readonly object _refusedGate = new();
    // Logins a service refused (or a QRZ account with no XML subscription), by service, with when to try them again.
    private readonly Dictionary<string, (string User, string Secret, DateTime RetryUtc)> _paused = new(StringComparer.Ordinal);
    private ServiceStatus? _lookupShown;
    private readonly bool _freeLookups;

    private const string QrzLogin = "qrz";
    private const string QrzSubscription = "qrz-subscription";
    private const string HamQthLogin = "hamqth";

    /// <summary>The logbook sync's part of the QRZ indicator.</summary>
    internal const string SyncPart = "sync";

    /// <summary>The upload queue's part of the QRZ indicator.</summary>
    internal const string UploadPart = "upload";

    /// <summary>
    /// After a service refuses the lookup login (or QRZ says the account has no XML subscription), that login is not tried
    /// again for this long (changing it, or a passing Test in Settings, ends the pause). Without it every new call on
    /// screen logged in again.
    /// </summary>
    internal static readonly TimeSpan RefusedLoginPause = TimeSpan.FromHours(1);

    /// <summary>
    /// After QRZ refuses the logbook key (HTTP 401/403 or RESULT=AUTH), the background sync and uploads leave that key alone
    /// for this long. A new key, a passing Test in Settings, Sync now, or Retry uploads ends the pause sooner. Without it an
    /// account QRZ will not serve was asked every 15 minutes for as long as Costas stayed open.
    /// </summary>
    internal static readonly TimeSpan RefusedKeyPause = TimeSpan.FromHours(6);

    // The logbook key QRZ last refused, and until when the background loops leave it alone. Guarded by _refusedGate.
    private (string Key, DateTime RetryUtc)? _refusedKey;

    /// <summary>
    /// Creates the service. <paramref name="handler"/> replaces the network (the fake servers in tests).
    /// <paramref name="freeLookups"/> false keeps the free lookup from going out (replayed recordings and tests, where the
    /// calls heard are not on the air): only a QRZ login the operator saved is used then.
    /// </summary>
    public QrzService(Session session, AppSettingsAccessor settings, ISecretStore secrets, QsoRepository qsos, UploadQueueRepository queue,
                      SyncStateRepository sync, CallsignCacheRepository cache, CountryFile countries, IClock clock, HttpMessageHandler? handler = null,
                      bool freeLookups = true)
    {
        _freeLookups = freeLookups;
        _session = session;
        _settings = settings;
        _secrets = secrets;
        _qsos = qsos;
        _queue = queue;
        _sync = sync;
        _cache = cache;
        _countries = countries;
        _clock = clock;
        _handler = handler;
        _http = MakeClient();
    }

    /// <summary>Waits between QRZ requests (lookups after a failure, the upload rate limit). Tests replace it so they do not wait.</summary>
    internal Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>Raised after a sync changed the log.</summary>
    public event Action? LogChanged;

    /// <summary>Raised with a running count during a sync.</summary>
    public event Action<int>? SyncProgress;

    /// <summary>Time of the last successful sync.</summary>
    public DateTime? LastSyncUtc { get; private set; }

    private string ProfileId => _settings.Current.Profile.Id;

    private string? Key => _secrets.Get(SecretNames.QrzLogbookKey(ProfileId));

    /// <summary>Starts the background loops.</summary>
    public void Start()
    {
        _ = Task.Run(() => LoopSupervisor.RunAsync("QRZ sync", () => SyncLoopAsync(_cts.Token), _cts.Token));
        _ = Task.Run(() => LoopSupervisor.RunAsync("QRZ upload", () => UploadLoopAsync(_cts.Token), _cts.Token));
        _ = Task.Run(() => LoopSupervisor.RunAsync("QRZ lookup", () => LookupLoopAsync(_cts.Token), _cts.Token));
    }

    /// <summary>Tests the logbook key with STATUS.</summary>
    public async Task<(bool Ok, string Message)> TestKeyAsync(string key, CancellationToken ct)
    {
        try
        {
            var s = await new QrzLogbookClient(Client()).StatusAsync(key, ct).ConfigureAwait(false);
            UnpauseKey(key);
            return (true, Loc.F("{0}: {1} contacts, {2} confirmed.", s.BookName, s.Count, s.Confirmed));
        }
        catch (QrzException ex)
        {
            return (false, LogbookErrorText(ex));
        }
    }

    /// <summary>
    /// Tests the QRZ username and password used for callsign lookups. A login QRZ accepts for an account without an XML
    /// subscription fails with a message that says so.
    /// </summary>
    public async Task<(bool Ok, string Message)> TestLookupAsync(string user, string password, CancellationToken ct)
    {
        try
        {
            var ok = await new QrzXmlClient(Client(), () => (user, password)).TestAsync(ct).ConfigureAwait(false);
            if (!ok) return (false, RefusedQrzText());
            Unpause(QrzLogin, user, password);
            Unpause(QrzSubscription, user, password);
            return (true, Loc.T("Lookups work."));
        }
        catch (CallsignLookupException ex) when (ex.NeedsSubscription)
        {
            return (false, NoSubscriptionText());
        }
        catch (CallsignLookupException ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Tests a HamQTH callsign and password, or a HamQTH API key (<c>hqk_…</c>) in the password.</summary>
    public async Task<(bool Ok, string Message)> TestHamQthAsync(string user, string secret, CancellationToken ct)
    {
        try
        {
            await new HamQthClient(Client(), () => (user, secret), () => _clock.UtcNow).TestAsync(ct).ConfigureAwait(false);
            Unpause(HamQthLogin, user, secret);
            return (true, Loc.T("HamQTH lookups work."));
        }
        catch (CallsignLookupException ex)
        {
            return (false, ex.IsAuth && ex.Message.StartsWith("HamQTH refused", StringComparison.Ordinal)
                ? Loc.T("HamQTH refused the callsign or password.")
                : ex.Message);
        }
    }

    /// <summary>
    /// The lookup source or a lookup login changed: forget remembered misses and this run's answers, so calls are asked
    /// about again with the new setup, and end any pause after a refused login.
    /// </summary>
    public void LookupSettingsChanged()
    {
        try
        {
            _cache.DeleteMisses();
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            Log.Warning(ex, "Clearing remembered lookup misses failed");
        }
        lock (_refusedGate) _paused.Clear();
        _lookups.Reset();
        _lookupShown = null;
        var plan = Plan();
        _session.SetService(ServiceNames.Lookup, plan is null ? OffStatus() : new ServiceStatus(ServiceHealth.Ok, plan.WorkingText, _clock.UtcNow));
    }

    // Said wherever QRZ refuses the lookup login: QRZ answers non-subscribers in different ways, so the reminder goes with it.
    internal static string RefusedQrzText() =>
        Loc.T("QRZ refused the username or password. QRZ lookups also need a paid QRZ XML subscription; the logbook API key does not include it.");

    internal static string NoSubscriptionText() =>
        Loc.T("QRZ accepted the login, but this account has no QRZ XML subscription. QRZ lookups need that paid subscription; the logbook API key does not include it.");

    // Said wherever QRZ refuses the logbook key with HTTP 403. The real wording of QRZ's reason has not been seen, so the
    // subscription is named as the likely cause, beside QRZ's own words.
    internal static string LogbookErrorText(QrzException ex) => ex.NeedsSubscription
        ? Loc.F("QRZ refused the logbook key ({0}). The likely cause is a QRZ account without a paid subscription, which QRZ's logbook API needs.", ex.Message)
        : ex.Message;

    /// <summary>True while the background loops leave <paramref name="key"/> alone after QRZ refused it.</summary>
    internal bool KeyPaused(string key)
    {
        lock (_refusedGate)
        {
            return _refusedKey is { } r && r.Key == key && _clock.UtcNow < r.RetryUtc;
        }
    }

    // Returns true the first time this key is refused (so the refusal is logged once, not on every retry).
    private bool PauseKey(string key)
    {
        lock (_refusedGate)
        {
            var first = _refusedKey is not { } r || r.Key != key;
            _refusedKey = (key, _clock.UtcNow + RefusedKeyPause);
            return first;
        }
    }

    private void UnpauseKey(string key)
    {
        lock (_refusedGate)
        {
            if (_refusedKey is { } r && r.Key == key) _refusedKey = null;
        }
    }

    /// <summary>Syncs now (the operator asked, so a key QRZ refused earlier is tried again). Returns a message for the status line.</summary>
    public Task<string> SyncNowAsync(CancellationToken ct) => SyncAsync(fromLoop: false, ct);

    /// <summary>One sync. From the background loop, a key QRZ refused is left alone until <see cref="RefusedKeyPause"/> ends.</summary>
    internal async Task<string> SyncAsync(bool fromLoop, CancellationToken ct)
    {
        var key = Key;
        if (key is null || !_settings.Current.Qrz.LogbookEnabled)
        {
            SetStatus(SyncPart, ServiceStatus.Off(Loc.T("QRZ logbook not set up")));
            return Loc.T("QRZ logbook is not set up.");
        }
        // The loop shows nothing of what this returns; the indicator still says why QRZ refused the key.
        if (fromLoop && KeyPaused(key)) return string.Empty;
        if (!await _syncLock.WaitAsync(0, ct).ConfigureAwait(false)) return Loc.T("A sync is already running.");
        try
        {
            var svc = new QrzSyncService(new QrzLogbookClient(Client()), _qsos, _sync, _countries, _clock);
            var r = await svc.SyncAsync(ProfileId, _settings.Current.Profile.Callsign, key, new Progress<int>(n => SyncProgress?.Invoke(n)), ct)
                .ConfigureAwait(false);
            _session.ReportIntegrationOperation(ServiceNames.Qrz, "sync", "ok");
            UnpauseKey(key);
            LastSyncUtc = _clock.UtcNow;
            SetStatus(SyncPart, new ServiceStatus(ServiceHealth.Ok, Loc.F("Synced {0} records", r.Fetched), _clock.UtcNow));
            if (r.Changed) LogChanged?.Invoke();
            return Loc.F("Synced: {0} fetched, {1} new.", r.Fetched, r.Inserted);
        }
        catch (QrzException ex)
        {
            _session.ReportIntegrationOperation(ServiceNames.Qrz, "sync", ex.IsAuth ? "auth" : "failed");
            var text = LogbookErrorText(ex);
            SetStatus(SyncPart, new ServiceStatus(ex.IsAuth ? ServiceHealth.Down : ServiceHealth.Degraded, text, _clock.UtcNow));
            if (!ex.IsAuth) Log.Warning("QRZ sync failed: {Message}", ex.Message);
            else if (PauseKey(key)) Log.Warning("QRZ refused the logbook key; sync and uploads paused until the key changes: {Message}", ex.Message);
            else Log.Information("QRZ still refuses the logbook key: {Message}", ex.Message);
            return text;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    /// <summary>The calls waiting for a lookup (for tests and diagnostics).</summary>
    public LookupQueue Lookups => _lookups;

    /// <summary>
    /// Asks for a call to be looked up. Each call is asked about at most once per run; the answer is kept in the local
    /// cache (30 days for a hit, 7 for a miss), so later runs read it from there without asking QRZ again. Network
    /// requests go one at a time, at most one a second.
    /// </summary>
    public void RequestLookup(string call, bool urgent)
    {
        if (EffectiveSource() == CallsignLookupOptions.Off) return;
        if (_lookups.Request(call, urgent, _clock.UtcNow) && _lookupWake.CurrentCount == 0) _lookupWake.Release();
    }

    /// <summary>
    /// Fills in stations from earlier lookups kept in the local cache. Reads only the database, never QRZ, so it is safe
    /// to run for every station heard. Those calls are not looked up again this run.
    /// </summary>
    public void FillFromCache(IReadOnlyCollection<string> calls)
    {
        if (calls.Count == 0) return;
        try
        {
            var found = _cache.GetFreshFound(calls, _clock.UtcNow);
            foreach (var e in found) _lookups.Settle(e.Call);
            if (found.Count > 0) _session.SetLookups(found);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            Log.Warning(ex, "Reading the lookup cache failed");
        }
    }

    private async Task LookupLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _lookupWake.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                while (_lookups.Next() is { } call)
                {
                    if (await LookupOneAsync(call, ct).ConfigureAwait(false)) await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Lookup loop error");
            }
        }
    }

    /// <summary>The lookup source in use: the one picked in Settings, or for older settings QRZ when a QRZ login is saved.</summary>
    public string EffectiveSource() =>
        _settings.Current.Lookup.Effective(_secrets.Get(SecretNames.QrzUsername) is not null && _secrets.Get(SecretNames.QrzPassword) is not null,
            _settings.Current.Qrz.LookupEnabled);

    // How the next call is looked up: the source, which login an IsAuth failure pauses, and the status texts.
    private sealed record LookupPlan(ICallsignSource Source, string AuthLogin, string User, string Secret, string WorkingText, string? Note);

    // Null when lookups are off or cannot run (the status already says why).
    private LookupPlan? Plan()
    {
        var source = EffectiveSource();
        if (source == CallsignLookupOptions.Off) return null;
        string? note = null;
        if (source == CallsignLookupOptions.Qrz)
        {
            var user = _secrets.Get(SecretNames.QrzUsername);
            var pass = _secrets.Get(SecretNames.QrzPassword);
            if (user is null || pass is null)
            {
                SetLookupStatus(new ServiceStatus(ServiceHealth.Down,
                    Loc.T("QRZ lookups are picked but no QRZ login is saved. Add it in Settings › Callsign lookup, or pick the free lookup."), _clock.UtcNow));
                return null;
            }
            if (IsPaused(QrzLogin, user, pass)) return null;
            if (!IsPaused(QrzSubscription, user, pass))
                return new LookupPlan(XmlClient(user, pass), QrzLogin, user, pass, Loc.T("QRZ lookups working"), null);
            // No XML subscription on this QRZ account: carry on with the free lookup rather than none.
            note = NoSubscriptionText() + " " + Loc.T("Using the free lookup instead.");
        }
        if (!_freeLookups)
        {
            SetLookupStatus(ServiceStatus.Off(Loc.T("Free lookups are not used while replaying recordings")));
            return null;
        }
        var hqUser = _secrets.Get(SecretNames.HamQthUsername) ?? string.Empty;
        var hqSecret = _secrets.Get(SecretNames.HamQthPassword);
        var withHamQth = hqSecret is not null && (hqUser.Length > 0 || HamQthClient.IsApiKey(hqSecret)) && !IsPaused(HamQthLogin, hqUser, hqSecret);
        var free = new FreeCallsignSource(new CallookClient(Client()), withHamQth ? HamQthFor(hqUser, hqSecret!) : null);
        return new LookupPlan(free, HamQthLogin, hqUser, hqSecret ?? string.Empty,
            withHamQth ? Loc.T("Free lookups working (callook.info and HamQTH)") : Loc.T("Free lookups working (callook.info, US calls)"), note);
    }

    private bool IsPaused(string login, string user, string secret)
    {
        lock (_refusedGate)
        {
            if (!_paused.TryGetValue(login, out var p)) return false;
            if (p.User == user && p.Secret == secret && _clock.UtcNow < p.RetryUtc) return true;
            _paused.Remove(login);
            return false;
        }
    }

    private void Pause(string login, string user, string secret, DateTime untilUtc)
    {
        lock (_refusedGate) _paused[login] = (user, secret, untilUtc);
    }

    private void Unpause(string login, string user, string secret)
    {
        lock (_refusedGate)
        {
            if (_paused.TryGetValue(login, out var p) && p.User == user && p.Secret == secret) _paused.Remove(login);
        }
    }

    // Returns true when a service was asked (so the next request waits a second).
    internal async Task<bool> LookupOneAsync(string call, CancellationToken ct)
    {
        var cached = _cache.GetFresh(call, _clock.UtcNow);
        if (cached is not null)
        {
            _lookups.Settle(call);
            if (cached.Found) _session.SetLookups([cached]);
            return false;
        }
        var plan = Plan();
        if (plan is null)
        {
            _lookups.Failed(call, RetryAfterPaused());
            if (EffectiveSource() == CallsignLookupOptions.Off) SetLookupStatus(OffStatus());
            return false;
        }
        if (!plan.Source.CanLookUp(call))
        {
            // A call outside the US with no HamQTH login: nothing free to ask. Its country still shows from the country file.
            _lookups.Settle(call);
            return false;
        }
        var service = plan.AuthLogin == QrzLogin ? ServiceNames.Qrz : ServiceNames.Lookup;
        try
        {
            var r = await new CallsignLookupService(plan.Source, _cache, _clock).LookupAsync(call, ct).ConfigureAwait(false);
            _session.ReportIntegrationOperation(service, "lookup", r is null ? "not_found" : "ok");
            _lookups.Settle(call);
            if (r is not null) _session.SetLookups([r]);
            SetLookupStatus(plan.Note is null
                ? new ServiceStatus(ServiceHealth.Ok, plan.WorkingText, _clock.UtcNow)
                : new ServiceStatus(ServiceHealth.Degraded, plan.Note, _clock.UtcNow));
        }
        catch (CallsignLookupException ex) when (ex.NeedsSubscription)
        {
            _session.ReportIntegrationOperation(service, "lookup", "auth");
            // QRZ took the login but will not answer lookups: use the free lookup for this call and the next ones.
            Pause(QrzSubscription, plan.User, plan.Secret, _clock.UtcNow + RefusedLoginPause);
            _lookups.Failed(call, _clock.UtcNow);
            SetLookupStatus(new ServiceStatus(ServiceHealth.Degraded, NoSubscriptionText() + " " + Loc.T("Using the free lookup instead."), _clock.UtcNow));
            Log.Warning("QRZ lookup: the account has no XML subscription; using the free lookup");
        }
        catch (CallsignLookupException ex) when (ex.IsAuth)
        {
            _session.ReportIntegrationOperation(service, "lookup", "auth");
            var retry = _clock.UtcNow + RefusedLoginPause;
            Pause(plan.AuthLogin, plan.User, plan.Secret, retry);
            if (plan.AuthLogin == QrzLogin)
            {
                _lookups.Failed(call, retry);
                SetLookupStatus(new ServiceStatus(ServiceHealth.Down,
                    Loc.F("{0} Lookups paused; check the QRZ login in Settings › Callsign lookup.", RefusedQrzText()), _clock.UtcNow));
                Log.Warning("QRZ lookup login refused; lookups paused until the credentials change: {Message}", ex.Message);
            }
            else
            {
                // HamQTH refused: US calls still go to callook.info, so only the rest wait for a new login.
                _lookups.Failed(call, _clock.UtcNow);
                SetLookupStatus(new ServiceStatus(ServiceHealth.Degraded,
                    Loc.F("{0} Calls outside the US are not looked up until the HamQTH login in Settings › Callsign lookup changes.", ex.Message), _clock.UtcNow));
                Log.Warning("HamQTH lookup login refused; HamQTH paused until the credentials change: {Message}", ex.Message);
            }
        }
        catch (CallsignLookupException ex)
        {
            _session.ReportIntegrationOperation(service, "lookup", "failed");
            // Unreachable or refused: try this call again later, and give the service a rest before the next one.
            _lookups.Failed(call, _clock.UtcNow + TimeSpan.FromMinutes(10));
            SetLookupStatus(new ServiceStatus(ServiceHealth.Degraded, Loc.F("{0} Lookups retrying.", ex.Message), _clock.UtcNow));
            Log.Information("Callsign lookup failed for {Call}: {Message}", call, ex.Message);
            await Delay(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
        }
        return true;
    }

    // While the QRZ login is paused, a call waits until the pause ends; otherwise (lookups off, no login) a minute.
    private DateTime RetryAfterPaused()
    {
        lock (_refusedGate)
        {
            return _paused.TryGetValue(QrzLogin, out var p) && p.RetryUtc > _clock.UtcNow ? p.RetryUtc : _clock.UtcNow + TimeSpan.FromMinutes(1);
        }
    }

    private static ServiceStatus OffStatus() => ServiceStatus.Off(Loc.T("Callsign lookups off"));

    // Only a change is published, so a steady stream of lookups does not churn the session.
    private void SetLookupStatus(ServiceStatus status)
    {
        if (_lookupShown is { } shown && shown.Health == status.Health && shown.Message == status.Message) return;
        _lookupShown = status;
        _session.SetService(ServiceNames.Lookup, status);
    }

    /// <summary>Makes every queued upload due now, also with a key QRZ refused earlier (the operator asked).</summary>
    public void RetryUploadsNow()
    {
        if (Key is { } key) UnpauseKey(key);
        _queue.RetryAllNow(_clock.UtcNow);
    }

    private async Task SyncLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await SyncAsync(fromLoop: true, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // Anything but a QRZ answer (the database busy, a network error): say so and keep the loop alive.
                Log.Error(ex, "QRZ sync failed");
                SetStatus(SyncPart, new ServiceStatus(ServiceHealth.Degraded, Loc.F("Sync failed: {0}", ex.Message), _clock.UtcNow));
            }
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, _settings.Current.Qrz.SyncMinutes)), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task UploadLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await UploadDueAsync(ct).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Upload loop error");
                await Task.Delay(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// One pass of the upload queue. The upload part of the QRZ indicator follows the uploader: Down or Degraded while it
    /// fails, Ok again once an upload goes through (the combined indicator still shows any other part that is failing).
    /// </summary>
    internal async Task UploadDueAsync(CancellationToken ct)
    {
        // A new station callsign gets a new client (its User-Agent names the call): upload through that one.
        if (_uploader is null || !ReferenceEquals(_uploadHttp, Client()))
        {
            _uploadHttp = Client();
            _uploader = new QrzUploadService(new QrzLogbookClient(_uploadHttp), _qsos, _queue, _clock, delay: (t, c) => Delay(t, c));
            _uploadShown = null;
            _uploadRaw = null;
        }
        var key = Key;
        if (key is null || !_settings.Current.Qrz.LogbookEnabled || !_settings.Current.Qrz.UploadOnComplete || _queue.Count() == 0)
        {
            // Nothing left to upload: an old upload failure no longer applies.
            if (_uploadShown is not null) ClearStatus(UploadPart);
            _uploadShown = null;
            _uploadRaw = null;
            return;
        }
        // QRZ refused this key: the queue waits (the indicator keeps saying why) until the key changes or the pause ends.
        if (KeyPaused(key)) return;
        var uploaded = await _uploader.ProcessDueAsync(key, ct, ProfileId).ConfigureAwait(false);
        if (uploaded > 0) LogChanged?.Invoke();
        if (_uploader.AuthFailure is { } refused)
        {
            if (PauseKey(key)) Log.Warning("QRZ refused the logbook key for an upload; uploads and sync paused until the key changes: {Message}", refused.Reason);
        }
        else if (uploaded > 0)
        {
            UnpauseKey(key);
        }
        // The uploader keeps its last status until something new happens; only a new one is shown.
        var raw = _uploader.Status;
        if (raw.Health == ServiceHealth.Off || ReferenceEquals(raw, _uploadRaw)) return;
        _uploadRaw = raw;
        var st = _uploader.AuthFailure is { } r
            ? new ServiceStatus(ServiceHealth.Down,
                LogbookErrorText(new QrzException(r.Reason ?? raw.Message, isAuth: true, needsSubscription: r.NeedsSubscription)), raw.SinceUtc)
            : raw;
        _uploadShown = st;
        SetStatus(UploadPart, st);
    }

    private QrzUploadService? _uploader;
    private HttpClient? _uploadHttp;
    private ServiceStatus? _uploadShown;
    private ServiceStatus? _uploadRaw;

    private HttpClient Client()
    {
        lock (_clientGate)
        {
            var call = _settings.Current.Profile.Callsign;
            if (call != _agentCall)
            {
                // The old client is not disposed: another loop may be mid-request with it, and disposing it made every
                // later upload fail for the rest of the run (the first run starts with no callsign, so it always changed).
                _agentCall = call;
                _http = MakeClient();
            }
            return _http;
        }
    }

    private readonly object _clientGate = new();

    // One XML client per login, so its session key is reused rather than logging in for every lookup.
    private QrzXmlClient XmlClient(string user, string password)
    {
        var http = Client();
        if (_xml is null || _xmlFor != (user, password, http))
        {
            _xml = new QrzXmlClient(http, () => (user, password));
            _xmlFor = (user, password, http);
        }
        return _xml;
    }

    // One HamQTH client per login, so its hour-long token is reused.
    private HamQthClient HamQthFor(string user, string secret)
    {
        var http = Client();
        if (_hamQth is null || _hamQthFor != (user, secret, http))
        {
            _hamQth = new HamQthClient(http, () => (user, secret), () => _clock.UtcNow);
            _hamQthFor = (user, secret, http);
        }
        return _hamQth;
    }

    // Every part of QRZ reports here; the indicator shows the combination, so one part working does not hide another failing.
    private void SetStatus(string part, ServiceStatus status) => _session.SetService(ServiceNames.Qrz, _status.Set(part, status));

    private void ClearStatus(string part)
    {
        if (_status.Clear(part) is { } now) _session.SetService(ServiceNames.Qrz, now);
    }

    private HttpClient MakeClient() => HttpFactory.Create(_settings.Current.Profile.Callsign, _handler);

    /// <inheritdoc />
    public void Dispose()
    {
        _cts.Cancel();
        _http.Dispose();
    }
}
