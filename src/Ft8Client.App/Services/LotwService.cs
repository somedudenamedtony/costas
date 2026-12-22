// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using Ft8Client.App.Engine;
using Ft8Client.Core.Geo;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Processes;
using Ft8Client.Core.Services;
using Ft8Client.Core.Time;
using Ft8Client.Data;
using Ft8Client.Data.Adif;
using Ft8Client.Data.Log;
using Ft8Client.Data.Secrets;
using Ft8Client.Integrations.Lotw;
using Ft8Client.Integrations.Net;
using Serilog;
using Ft8Client.App.Localization;

namespace Ft8Client.App.Services;

/// <summary>
/// LoTW in the background: downloads confirmations (what DXCC and WAS credit), signs and uploads contacts through
/// TQSL, and keeps ARRL's list of LoTW users for "Uses LoTW". All optional; nothing here is needed to operate. In
/// simulation nothing is downloaded into the log or uploaded.
/// </summary>
public sealed class LotwService : IDisposable
{
    /// <summary>How old the cached LoTW user list may get before it is downloaded again.</summary>
    public static readonly TimeSpan UserListMaxAge = TimeSpan.FromDays(7);

    private const string SyncTarget = "lotw";

    // The first download a year at a time (LotwSweep): when it started, and the next part to fetch (-1 when none is under
    // way; sync_state cannot clear a stored number).
    internal const string SweepTarget = "lotw-sweep";
    private readonly HttpMessageHandler? _handler;
    private readonly Session _session;
    private readonly AppSettingsAccessor _settings;
    private readonly ISecretStore _secrets;
    private readonly QsoRepository _qsos;
    private readonly SyncStateRepository _sync;
    private readonly CountryFile _countries;
    private readonly IClock _clock;
    private readonly bool _allowed;
    private readonly string _userListFile;
    private readonly string _uploadFolder;
    private readonly TqslUploader _tqsl;
    private readonly CancellationTokenSource _cts = new();
    private int _uploadWanted;
    private int _autoUploading;
    private readonly SemaphoreSlim _downloadLock = new(1, 1);
    private readonly SemaphoreSlim _uploadLock = new(1, 1);
    private readonly Lock _lightGate = new();
    // What the light says about downloads and about TQSL uploads; Light() shows the one that needs a look.
    private ServiceStatus? _downloadLight;
    private ServiceStatus? _uploadLight;

    /// <summary>
    /// Creates the service. <paramref name="allowed"/> is false in simulation. <paramref name="handler"/> replaces the
    /// network for the confirmation download (tests).
    /// </summary>
    public LotwService(Session session, AppSettingsAccessor settings, ISecretStore secrets, QsoRepository qsos, SyncStateRepository sync,
                       CountryFile countries, AppPaths paths, IClock clock, IProcessGuard guard, bool allowed, HttpMessageHandler? handler = null)
    {
        _handler = handler;
        _session = session;
        _settings = settings;
        _secrets = secrets;
        _qsos = qsos;
        _sync = sync;
        _countries = countries;
        _clock = clock;
        _allowed = allowed;
        _userListFile = Path.Combine(paths.Cache, "lotw-user-activity.csv");
        _uploadFolder = Path.Combine(paths.Temp, "lotw");
        _tqsl = new TqslUploader(guard);
    }

    /// <summary>Raised after confirmations changed the log.</summary>
    public event Action? LogChanged;

    /// <summary>Raised when a new LoTW user list is in use.</summary>
    public event Action<LotwUsers>? UsersChanged;

    /// <summary>The LoTW user list in use; <see cref="LotwUsers.None"/> until one is loaded.</summary>
    public LotwUsers Users { get; private set; } = LotwUsers.None;

    /// <summary>Time of the last successful confirmation download.</summary>
    public DateTime? LastDownloadUtc { get; private set; }

    /// <summary>What the last upload did, for Settings and the Log view.</summary>
    public string? LastUploadText { get; private set; }

    private string ProfileId => _settings.Current.Profile.Id;

    /// <summary>Starts the background loops.</summary>
    public void Start()
    {
        ShowStatus(null);
        _ = Task.Run(() => LoopSupervisor.RunAsync("LoTW user list", () => UserListAsync(_cts.Token), _cts.Token));
        _ = Task.Run(() => LoopSupervisor.RunAsync("LoTW download", () => DownloadLoopAsync(_cts.Token), _cts.Token));
    }

    /// <summary>The TQSL found from the settings, or null.</summary>
    public string? TqslPath => TqslUploader.Find(_settings.Current.Lotw.TqslPath);

    /// <summary>Called when a contact is stored: signs and uploads it when the operator asked for that.</summary>
    public void OnLogged(QsoRecord q)
    {
        var o = _settings.Current.Profile.Lotw;
        if (!_allowed || !o.UploadOnComplete || q.Source != QsoSource.Local) return;
        Interlocked.Exchange(ref _uploadWanted, 1);
        if (Interlocked.CompareExchange(ref _autoUploading, 1, 0) == 0) _ = Task.Run(() => AutoUploadAsync(_cts.Token));
    }

    // Uploads until nothing new is waiting: a contact logged while TQSL runs is sent by a second run straight after, and a
    // run that failed (LoTW unreachable, TQSL refused) is tried again after 2, 4, 8 ... up to 60 minutes.
    private async Task AutoUploadAsync(CancellationToken ct)
    {
        var failures = 0;
        try
        {
            while (true)
            {
                if (Interlocked.Exchange(ref _uploadWanted, 0) == 0)
                {
                    Interlocked.Exchange(ref _autoUploading, 0);
                    // A contact logged just now, after the check above: carry on rather than leave it waiting.
                    if (Volatile.Read(ref _uploadWanted) == 0 || Interlocked.CompareExchange(ref _autoUploading, 1, 0) != 0) return;
                    continue;
                }
                if (!_settings.Current.Profile.Lotw.UploadOnComplete) continue;
                var (_, retry) = await UploadAsync(ct).ConfigureAwait(false);
                if (!retry)
                {
                    failures = 0;
                    continue;
                }
                failures++;
                await Task.Delay(RetryDelay(failures), ct).ConfigureAwait(false);
                Interlocked.Exchange(ref _uploadWanted, 1);
            }
        }
        catch (OperationCanceledException)
        {
            Interlocked.Exchange(ref _autoUploading, 0);
        }
    }

    /// <summary>How long automatic upload waits after <paramref name="failures"/> failed runs in a row.</summary>
    internal static TimeSpan RetryDelay(int failures) => TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, Math.Clamp(failures, 1, 6))));

    /// <summary>
    /// How long the background download waits after <paramref name="failures"/> failed downloads in a row: 30 minutes,
    /// doubling, never longer than the normal <paramref name="interval"/>.
    /// </summary>
    internal static TimeSpan DownloadRetryDelay(int failures, TimeSpan interval) =>
        TimeSpan.FromMinutes(Math.Min(interval.TotalMinutes, 30 * Math.Pow(2, Math.Clamp(failures, 1, 10) - 1)));

    /// <summary>Downloads new confirmations now. Returns a message for the status line.</summary>
    public async Task<string> DownloadNowAsync(CancellationToken ct) => (await DownloadAsync(ct).ConfigureAwait(false)).Text;

    // The status-line message, and whether to wait the usual interval (false when LoTW failed and should be tried sooner).
    private async Task<(string Text, bool Ok)> DownloadAsync(CancellationToken ct)
    {
        var o = _settings.Current.Profile.Lotw;
        var password = _secrets.Get(SecretNames.LotwPassword(ProfileId));
        if (!_allowed) return (Loc.T("LoTW is not used in simulation."), true);
        if (!o.Enabled || string.IsNullOrWhiteSpace(o.Username) || string.IsNullOrEmpty(password))
        {
            ShowStatus(null);
            return (Loc.T("LoTW is not set up. Add your LoTW login in Settings."), true);
        }
        if (!await _downloadLock.WaitAsync(0, ct).ConfigureAwait(false)) return (Loc.T("A LoTW download is already running."), true);
        try
        {
            var call = _settings.Current.Profile.Callsign;
            var (last, _) = _sync.Get(ProfileId, SyncTarget);
            var since = last?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            // The report client keeps its own, longer deadlines (LoTW can take many minutes to start sending).
            using var http = HttpFactory.Create(call, _handler, LotwReportClient.TotalTimeout + TimeSpan.FromMinutes(1));
            var client = new LotwReportClient(http);
            // A first download already going a year at a time carries on where it stopped (also after a restart).
            if (last is null && _sync.Get(ProfileId, SweepTarget) is ({ } sweepStarted, >= 0L and var part))
                return await SweepAsync(client, o.Username!, password, call, sweepStarted, (int)part, ct).ConfigureAwait(false);
            SetDownloadLight(new ServiceStatus(ServiceHealth.Ok, Loc.T("Downloading LoTW confirmations"), _clock.UtcNow));
            var report = await client.FetchAsync(o.Username!, password, since, call, ct).ConfigureAwait(false);
            _session.ReportIntegrationOperation(ServiceNames.Lotw, "sync", report.Ok ? "ok" : "failed");
            if (!report.Ok && last is null && report.Incomplete)
            {
                // The whole log would not come in time, and every retry started again from the first confirmation (a
                // 0.1.1047 run hit the 30-minute limit three times). Ask for it a year at a time instead.
                Log.Warning("LoTW first download incomplete ({Message}); downloading a year at a time", report.Error);
                var started = _clock.UtcNow;
                _sync.Set(ProfileId, SweepTarget, started, 0);
                return await SweepAsync(client, o.Username!, password, call, started, 0, ct).ConfigureAwait(false);
            }
            if (!report.Ok)
            {
                var refused = LoginRefused(report.Error!);
                SetDownloadLight(new ServiceStatus(refused ? ServiceHealth.Down : ServiceHealth.Degraded, report.Error!, _clock.UtcNow));
                Log.Warning("LoTW download failed: {Message}", report.Error);
                // A refused login is asked again at the usual interval (or when the operator presses Download now), not
                // sooner: retrying cannot help until the password changes.
                return (report.Error!, refused);
            }
            var records = report.Records
                .Select(r => AdifMapper.ToQso(r, ProfileId, call, QsoSource.Lotw, _countries))
                .OfType<QsoRecord>()
                .ToList();
            var (matched, added) = records.Count == 0 ? (0, 0) : _qsos.ApplyLotwConfirmations(records);
            if (DateTime.TryParse(report.LastQsl, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var lastQsl))
                _sync.Set(ProfileId, SyncTarget, lastQsl.AddSeconds(1), null); // qso_qslsince is inclusive: the last one came back every time
            LastDownloadUtc = _clock.UtcNow;
            var text = records.Count == 0 ? Loc.T("No new LoTW confirmations") : records.Count == 1 ? Loc.T("1 new LoTW confirmation") : Loc.F("{0} new LoTW confirmations", records.Count);
            SetDownloadLight(new ServiceStatus(ServiceHealth.Ok, text, _clock.UtcNow));
            Log.Information("LoTW download: {Count} confirmations ({Matched} matched, {Added} added)", records.Count, matched, added);
            if (records.Count > 0) LogChanged?.Invoke();
            return (added > 0 ? Loc.F("{0}; {1} were not in the log and were added.", text, added) : text + ".", true);
        }
        finally
        {
            _downloadLock.Release();
        }
    }

    // Fetches the parts of a first download from part `from` on, saving progress after each, so a failure (or a restart)
    // carries on with the part that failed. When the last part is in, the usual qso_qslsince download takes over from a day
    // before the sweep began, so confirmations that arrived while it ran come next time.
    private async Task<(string Text, bool Ok)> SweepAsync(LotwReportClient client, string login, string password, string call,
        DateTime sweepStarted, int from, CancellationToken ct)
    {
        int count = 0, added = 0;
        for (var part = from; part < LotwSweep.Count; part++)
        {
            var (start, end) = LotwSweep.Part(sweepStarted.Year, part);
            SetDownloadLight(new ServiceStatus(ServiceHealth.Ok, Loc.T("Downloading LoTW confirmations"), _clock.UtcNow));
            var report = await client.FetchAsync(login, password, null, call, ct, start, end).ConfigureAwait(false);
            _session.ReportIntegrationOperation(ServiceNames.Lotw, "sync", report.Ok ? "ok" : "failed");
            if (!report.Ok)
            {
                if (count > 0) LogChanged?.Invoke();
                var refused = LoginRefused(report.Error!);
                SetDownloadLight(new ServiceStatus(refused ? ServiceHealth.Down : ServiceHealth.Degraded, report.Error!, _clock.UtcNow));
                Log.Warning("LoTW download failed (part {Part} of {Count}): {Message}", part + 1, LotwSweep.Count, report.Error);
                return (report.Error!, refused);
            }
            var records = report.Records
                .Select(r => AdifMapper.ToQso(r, ProfileId, call, QsoSource.Lotw, _countries))
                .OfType<QsoRecord>()
                .ToList();
            if (records.Count > 0) added += _qsos.ApplyLotwConfirmations(records).Added;
            count += records.Count;
            _sync.Set(ProfileId, SweepTarget, sweepStarted, part + 1);
        }
        _sync.Set(ProfileId, SyncTarget, sweepStarted.AddDays(-1), null);
        _sync.Set(ProfileId, SweepTarget, sweepStarted, -1);
        LastDownloadUtc = _clock.UtcNow;
        var text = count == 0 ? Loc.T("No new LoTW confirmations") : count == 1 ? Loc.T("1 new LoTW confirmation") : Loc.F("{0} new LoTW confirmations", count);
        SetDownloadLight(new ServiceStatus(ServiceHealth.Ok, text, _clock.UtcNow));
        Log.Information("LoTW first download by year: {Count} confirmations ({Added} added)", count, added);
        if (count > 0) LogChanged?.Invoke();
        return (added > 0 ? Loc.F("{0}; {1} were not in the log and were added.", text, added) : text + ".", true);
    }

    /// <summary>Signs and uploads every contact LoTW does not have yet through TQSL. Returns a message for the status line.</summary>
    public async Task<string> UploadNowAsync(CancellationToken ct) => (await UploadAsync(ct).ConfigureAwait(false)).Text;

    // The status-line message, and whether the run should be tried again later (TQSL ran and failed, the file could not be
    // written, or another upload was running and may have missed the newest contact).
    private async Task<(string Text, bool Retry)> UploadAsync(CancellationToken ct)
    {
        if (!_allowed) return (Loc.T("Nothing is uploaded to LoTW in simulation."), false);
        var tqsl = TqslPath;
        if (tqsl is null)
        {
            var missing = Remember(Loc.T("TQSL not found. Install TQSL from ARRL or set its path in Settings."));
            SetUploadLight(new ServiceStatus(ServiceHealth.Down, missing, _clock.UtcNow));
            return (missing, false);
        }
        if (!await _uploadLock.WaitAsync(0, ct).ConfigureAwait(false)) return (Loc.T("A LoTW upload is already running."), true);
        string? file = null;
        try
        {
            var pending = _qsos.PendingLotw(_settings.Current.Profile.Callsign);
            if (pending.Count == 0)
            {
                SetUploadLight(null);
                return (Remember(Loc.T("Every contact is already on LoTW.")), false);
            }
            Directory.CreateDirectory(_uploadFolder);
            file = Path.Combine(_uploadFolder, $"upload-{_clock.UtcNow:yyyyMMddHHmmss}.adi");
            await File.WriteAllTextAsync(file, AdifWriter.Document(pending.Select(AdifMapper.ToAdif), _clock.UtcNow), ct).ConfigureAwait(false);
            var r = await _tqsl.UploadAsync(tqsl, file, _settings.Current.Profile.Lotw.StationLocation, ct).ConfigureAwait(false);
            _session.ReportIntegrationOperation(ServiceNames.Lotw, "upload", r.Uploaded ? "ok" : "failed");
            if (r.Uploaded) _qsos.SetLotwUploadState(pending.Select(q => q.Id), UploadState.Uploaded);
            Log.Information("TQSL upload of {Count} contacts: {Message}", pending.Count, r.Message);
            var said = Remember(r.Uploaded ? Loc.F("{0} ({1} contacts).", r.Message, pending.Count) : r.Message + ".");
            SetUploadLight(new ServiceStatus(UploadHealth(r), said, _clock.UtcNow));
            return (said, !r.Uploaded);
        }
        catch (IOException ex)
        {
            var said = Remember(Loc.F("Could not write the file for TQSL: {0}", ex.Message));
            SetUploadLight(new ServiceStatus(ServiceHealth.Degraded, said, _clock.UtcNow));
            return (said, true);
        }
        finally
        {
            if (file is not null)
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                }
            }
            _uploadLock.Release();
        }
    }

    private string Remember(string text)
    {
        LastUploadText = text;
        return text;
    }

    private void ShowStatus(string? text)
    {
        var o = _settings.Current.Profile.Lotw;
        if (!_allowed || !o.Enabled) SetDownloadLight(null);
        else if (text is not null) SetDownloadLight(new ServiceStatus(ServiceHealth.Ok, text, _clock.UtcNow));
    }

    /// <summary>
    /// How a TQSL run that did not upload shows on the light: red when nothing changes until the operator fixes something
    /// (TQSL could not start or read the file, no usable certificate or Station Location, a command TQSL did not take),
    /// amber when a later run can work (LoTW unreachable, refused or odd, TQSL cancelled or too slow).
    /// </summary>
    internal static ServiceHealth UploadHealth(TqslResult r) => r.Uploaded ? ServiceHealth.Ok
        : r.Code is -1 && r.Message.StartsWith("Could not start", StringComparison.Ordinal) ? ServiceHealth.Down
        : r.Code is 4 or 5 or 6 or 7 or 10 ? ServiceHealth.Down
        : ServiceHealth.Degraded;

    /// <summary>True when LoTW's answer to a download says it did not take the login name or password.</summary>
    internal static bool LoginRefused(string error) => error.Contains("login", StringComparison.Ordinal);

    /// <summary>
    /// What the LoTW light shows from the latest download and upload outcomes: a problem with either before good news,
    /// red before amber, otherwise the download's news (or the upload's when downloads are off). Off when neither has
    /// anything to say.
    /// </summary>
    internal static ServiceStatus Light(ServiceStatus? download, ServiceStatus? upload)
    {
        static int Rank(ServiceStatus? s) => s?.Health switch { ServiceHealth.Down => 2, ServiceHealth.Degraded => 1, _ => 0 };
        if (Rank(upload) > Rank(download)) return upload!;
        return download ?? upload ?? ServiceStatus.Off(Loc.T("LoTW off"));
    }

    private void SetDownloadLight(ServiceStatus? status)
    {
        lock (_lightGate)
        {
            _downloadLight = status;
            _session.SetService(ServiceNames.Lotw, Light(_downloadLight, _uploadLight));
        }
    }

    private void SetUploadLight(ServiceStatus? status)
    {
        lock (_lightGate)
        {
            _uploadLight = status;
            _session.SetService(ServiceNames.Lotw, Light(_downloadLight, _uploadLight));
        }
    }

    // Downloads every DownloadHours; after a failed download (LoTW slow or down) tries again sooner, from 30 minutes up.
    private async Task DownloadLoopAsync(CancellationToken ct)
    {
        var failures = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var ok = true;
                if (_allowed && _settings.Current.Profile.Lotw.Enabled) (_, ok) = await DownloadAsync(ct).ConfigureAwait(false);
                else ShowStatus(null);
                failures = ok ? 0 : failures + 1;
                var interval = TimeSpan.FromHours(Math.Max(1, _settings.Current.Lotw.DownloadHours));
                await Task.Delay(ok ? interval : DownloadRetryDelay(failures, interval), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "LoTW download loop");
                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(30), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    // Loads the cached list, then downloads a new one when it is a week old. Keeps uploads from the last two years.
    private async Task UserListAsync(CancellationToken ct)
    {
        try
        {
            if (File.Exists(_userListFile)) Load(File.GetLastWriteTimeUtc(_userListFile));
            if (!_settings.Current.Lotw.UserList || _clock.UtcNow - Users.FetchedUtc < UserListMaxAge) return;
            using var http = HttpFactory.Create(_settings.Current.Profile.Callsign, timeout: LotwUserListClient.Timeout);
            if (await new LotwUserListClient(http).DownloadAsync(_userListFile, ct).ConfigureAwait(false)) Load(_clock.UtcNow);
            else Log.Information("LoTW user list unavailable; using {What}", Users.Count > 0 ? "the cached copy" : "nothing");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Log.Warning(ex, "Could not load the LoTW user list");
        }
    }

    private void Load(DateTime fetchedUtc)
    {
        using var reader = new StreamReader(_userListFile);
        Users = LotwUsers.Parse(reader, fetchedUtc, _clock.UtcNow.AddYears(-2));
        UsersChanged?.Invoke(Users);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
