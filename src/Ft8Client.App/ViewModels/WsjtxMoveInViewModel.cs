// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ft8Client.App.Localization;
using Ft8Client.Core.Geo;
using Ft8Client.Data.Adif;
using Ft8Client.Data.Log;
using Ft8Client.Data.Wsjtx;

namespace Ft8Client.App.ViewModels;

/// <summary>
/// Log › Move in from WSJT-X: brings WSJT-X's log into the Costas log and its <c>ALL.TXT</c> decodes into the decode
/// journal, in the background. WSJT-X's files are only read. Contacts brought in are never uploaded (they are not sent
/// to LoTW, QRZ or any logger). Stopping, or closing the window, keeps what is done; moving in again carries on from
/// there and later reads only what WSJT-X has added since.
/// </summary>
public sealed partial class WsjtxMoveInViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<WsjtxInstall>> _find;
    private readonly QsoRepository _qsos;
    private readonly CountryFile _countries;
    private readonly Func<(string ProfileId, string Callsign)> _profile;
    private readonly string _journalFolder;
    private readonly Action _logChanged;
    private CancellationTokenSource? _cts;

    /// <summary>Creates the view model and looks for WSJT-X.</summary>
    /// <param name="find">Lists the WSJT-X set-ups on this computer.</param>
    /// <param name="qsos">The log.</param>
    /// <param name="countries">For each contact's country.</param>
    /// <param name="profile">The active profile's id and callsign.</param>
    /// <param name="journalFolder">The decode journal folder.</param>
    /// <param name="logChanged">Called on the UI thread after contacts were added.</param>
    public WsjtxMoveInViewModel(Func<IReadOnlyList<WsjtxInstall>> find, QsoRepository qsos, CountryFile countries,
        Func<(string ProfileId, string Callsign)> profile, string journalFolder, Action logChanged)
    {
        _find = find;
        _qsos = qsos;
        _countries = countries;
        _profile = profile;
        _journalFolder = journalFolder;
        _logChanged = logChanged;
        Refresh();
    }

    /// <summary>WSJT-X set-ups with a log or decodes.</summary>
    public ObservableCollection<WsjtxSourceRow> Sources { get; } = [];

    /// <summary>Something was found.</summary>
    public bool HasSources => Sources.Count > 0;

    /// <summary>Bring in the log.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IncludeLog { get; set; } = true;

    /// <summary>Bring in the decodes.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IncludeDecodes { get; set; } = true;

    /// <summary>A move-in is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(StopCommand))]
    public partial bool Running { get; set; }

    /// <summary>Progress of the current step, 0 to 100.</summary>
    [ObservableProperty]
    public partial double Progress { get; set; }

    /// <summary>What is happening, or what happened.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>The move-in started last, for tests to wait on.</summary>
    internal Task? Current { get; private set; }

    /// <summary>Looks for WSJT-X again.</summary>
    [RelayCommand]
    public void Refresh()
    {
        if (Running) return;
        Sources.Clear();
        try
        {
            foreach (var i in _find())
            {
                var row = new WsjtxSourceRow(i);
                if (row.HasData) Sources.Add(row);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.Warning(e, "Could not look for WSJT-X");
        }
        OnPropertyChanged(nameof(HasSources));
        Status = HasSources ? string.Empty : Loc.T("No WSJT-X log or decodes were found on this computer.");
    }

    private bool CanStart() => !Running && (IncludeLog || IncludeDecodes);

    /// <summary>Starts moving in the chosen set-ups.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task Start()
    {
        var rows = Sources.Where(s => s.IsSelected).ToList();
        if (rows.Count == 0)
        {
            Status = Loc.T("Choose at least one WSJT-X to bring in.");
            return Task.CompletedTask;
        }
        _cts = new CancellationTokenSource();
        Running = true;
        Progress = 0;
        Current = RunAsync(rows, IncludeLog, IncludeDecodes, _cts.Token);
        return Current;
    }

    private bool CanStop() => Running;

    /// <summary>Stops after the current batch; what is done is kept.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    public void Stop() => _cts?.Cancel();

    private async Task RunAsync(IReadOnlyList<WsjtxSourceRow> rows, bool log, bool decodes, CancellationToken ct)
    {
        var lines = new List<string>();
        var stopped = false;
        try
        {
            foreach (var row in rows)
            {
                if (ct.IsCancellationRequested)
                {
                    stopped = true;
                    break;
                }
                if (log && row.Install.LogFile is { } logFile)
                {
                    Status = Loc.F("Bringing in the log from {0}…", row.Name);
                    var (profileId, call) = _profile();
                    var r = await Task.Run(() => WsjtxLogImporter.Import(_qsos, logFile, profileId, call, _countries), CancellationToken.None);
                    lines.Add(LogLine(row.Name, r));
                    if (r.Imported > 0) _logChanged();
                }
                if (decodes && row.DecodeFiles.Count > 0)
                {
                    Status = Loc.F("Bringing in the decodes from {0}…", row.Name);
                    Progress = 0;
                    var progress = new Progress<WsjtxImportProgress>(p => Progress = p.Fraction * 100);
                    var importer = new AllTxtImporter(_journalFolder);
                    var r = await Task.Run(() => importer.Import(row.DecodeFiles, progress, ct), CancellationToken.None);
                    lines.Add(DecodeLine(row.Name, r));
                    if (!r.Completed)
                    {
                        stopped = true;
                        break;
                    }
                }
            }
            if (stopped) lines.Add(Loc.T("Stopped. What was brought in is kept; Move in again carries on from where it stopped."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Serilog.Log.Warning(e, "Moving in from WSJT-X failed");
            lines.Add(Loc.F("Could not finish: {0} What was brought in is kept; Move in again carries on from there.", e.Message));
        }
        finally
        {
            Running = false;
            _cts?.Dispose();
            _cts = null;
        }
        Status = string.Join("\n", lines);
    }

    /// <summary>The result line for a log.</summary>
    internal static string LogLine(string name, AdifImportResult r) =>
        Loc.F("Log from {0}: {1} new contacts, {2} already in your log, {3} skipped.", name, r.Imported, r.Merged, r.Skipped);

    /// <summary>The result line for decodes, naming files whose layout Costas could not read.</summary>
    internal static string DecodeLine(string name, AllTxtImportResult r)
    {
        var text = Loc.F("Decodes from {0}: {1} lines added.", name, r.Imported.ToString("N0", CultureInfo.CurrentCulture));
        if (r.OtherModes > 0) text += " " + Loc.F("{0} lines for other modes left out.", r.OtherModes.ToString("N0", CultureInfo.CurrentCulture));
        if (r.NotUnderstood > 0) text += " " + Loc.F("{0} lines in a layout Costas does not read left out.", r.NotUnderstood.ToString("N0", CultureInfo.CurrentCulture));
        var unsupported = r.Files.Where(f => f.Unsupported).Select(f => Path.GetFileName(f.Path)).ToList();
        if (unsupported.Count > 0) text += " " + Loc.F("Not supported (written by an older WSJT-X): {0}.", string.Join(", ", unsupported));
        return text;
    }
}
