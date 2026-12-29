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
using Ft8Client.App.Services;
using Ft8Client.Core.Awards;
using Ft8Client.Core.Bands;
using Ft8Client.Core.Geo;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Messages;
using Ft8Client.Core.Neighbours;
using Ft8Client.Core.Ranking;
using Ft8Client.App.Localization;

namespace Ft8Client.App.ViewModels;

/// <summary>
/// The Awards view: DXCC, 5-band DXCC, WAS, WAZ and VUCC progress from the log (or, with the QRZ.com choice, every QRZ
/// operating award), and the countries still needed with when the operator has heard each one.
/// </summary>
public sealed partial class AwardsViewModel : ObservableObject
{
    /// <summary>The scope that means "not worked on any band".</summary>
    public const string AnyBand = "Any band";

    /// <summary>The award program choice for ARRL's DXCC, WAS and VUCC and CQ's WAZ (the default).</summary>
    public const string ArrlProgram = "ARRL and CQ";

    /// <summary>The award program choice for QRZ.com's operating awards.</summary>
    public const string QrzProgram = "QRZ.com";

    /// <summary>The DXCC card's key, selected at first.</summary>
    public const string DxccKey = "dxcc";

    /// <summary>The QRZ DX World Award card's key.</summary>
    public const string DxWorldKey = "qrz-dx";

    /// <summary>Detail filter: what the award still needs (not worked at all).</summary>
    public const string ShowNeeded = "Still needed";

    /// <summary>Detail filter: worked, not confirmed.</summary>
    public const string ShowUnconfirmed = "Worked, not confirmed";

    /// <summary>Detail filter: confirmed.</summary>
    public const string ShowConfirmed = "Confirmed";

    /// <summary>Detail filter: everything.</summary>
    public const string ShowEverything = "Everything";

    /// <summary>Most rows the details list shows at once.</summary>
    public const int MaxDetailRows = 500;

    private readonly Func<LogIndex> _log;
    private readonly CountryFile _countries;
    private readonly HeardHistoryService _history;
    private readonly Func<DateTime> _now;
    private AwardSummary? _summary;
    private bool _filling;
    private Core.Dxpeditions.DxpeditionCalendar _dxpeditions = Core.Dxpeditions.DxpeditionCalendar.Empty;

    /// <summary>The stations heard now and the band, for "Heard now" on the DXpeditions list. Set by the owner.</summary>
    public Func<(string Band, IReadOnlyList<Core.Stations.Station> Stations)>? HeardNow { get; init; }

    /// <summary>DXpeditions on the air now (NG3K), the new countries first.</summary>
    public ObservableCollection<DxpeditionRowViewModel> DxpeditionsOnAir { get; } = [];

    /// <summary>DXpeditions starting in the next two weeks.</summary>
    public ObservableCollection<DxpeditionRowViewModel> DxpeditionsSoon { get; } = [];

    /// <summary>"12 on the air · list from NG3K, read 07 Nov", or why there is none.</summary>
    [ObservableProperty]
    public partial string DxpeditionText { get; set; } = Loc.T("The DXpedition list has not been read yet.");

    /// <summary>The starting-soon heading is shown.</summary>
    [ObservableProperty]
    public partial bool HasDxpeditionsSoon { get; set; }

    /// <summary>Uses a new DXpedition list. UI thread.</summary>
    public void SetDxpeditions(Core.Dxpeditions.DxpeditionCalendar calendar)
    {
        _dxpeditions = calendar;
        FillDxpeditions();
    }

    private Core.Cluster.ClusterSpots _clusterSpots = Core.Cluster.ClusterSpots.Empty;
    private bool _clusterOn;

    /// <summary>The band and mode being worked, for the cluster list. Set by the owner.</summary>
    public Func<(string Band, Core.Mode Mode)>? Working { get; init; }

    /// <summary>The frequency table, for which cluster spots are of the mode being worked. Set by the owner.</summary>
    public Core.Bands.FrequencyTable? Frequencies { get; init; }

    /// <summary>Count a country as worked only when confirmed (the ranking setting). Set by the owner.</summary>
    public Func<bool>? ConfirmedOnly { get; init; }

    /// <summary>
    /// Changes band for a cluster row's Go to button (band, mode), through the same path as the band menu. Only an
    /// operator's click calls it. Set by the owner.
    /// </summary>
    public Action<string, Core.Mode>? GoToBand { get; init; }

    /// <summary>Needed stations spotted on the DX cluster in the mode being worked, new countries first.</summary>
    public ObservableCollection<ClusterSpotRowViewModel> ClusterSpots { get; } = [];

    /// <summary>"3 needed stations spotted in the last 30 minutes", or why there are none.</summary>
    [ObservableProperty]
    public partial string ClusterText { get; set; } = Loc.T("DX cluster spots are off. Settings > Who to call > DX cluster turns them on.");

    /// <summary>Uses new cluster spots; <paramref name="on"/> says whether the cluster is set up at all. UI thread.</summary>
    public void SetClusterSpots(Core.Cluster.ClusterSpots spots, bool on)
    {
        _clusterSpots = spots;
        _clusterOn = on;
        FillClusterSpots();
    }

    /// <summary>Fills the cluster list from the spots, the log and the band and mode being worked. UI thread.</summary>
    public void FillClusterSpots()
    {
        ClusterSpots.Clear();
        if (!_clusterOn)
        {
            ClusterText = Loc.T("DX cluster spots are off. Settings > Who to call > DX cluster turns them on.");
            return;
        }
        var now = _now();
        var (band, mode) = Working?.Invoke() ?? ("20m", Core.Mode.Ft8);
        var modeName = Core.Cluster.ClusterModeFilter.ModeName(mode);
        var needed = Frequencies is null ? []
            : Core.Cluster.ClusterNeeds.Find(_clusterSpots, _log(), _countries, mode, Frequencies, now, ConfirmedOnly?.Invoke() ?? false);
        foreach (var n in needed.Take(MaxClusterRows))
        {
            var here = string.Equals(n.Band, band, StringComparison.OrdinalIgnoreCase);
            ClusterSpots.Add(new ClusterSpotRowViewModel(n.Spot.DxCall, n.Entity.Name, StationText.Need(n.Need, n.Band), n.Need == NeedTag.NewCountry,
                Core.Cluster.ClusterText.Khz(n.Spot.FrequencyHz) + " · " + Core.Cluster.ClusterText.Details(n.Spot, now), n.Band,
                here ? string.Empty : Loc.F("Go to {0}", BandPlan.Display(n.Band))));
        }
        ClusterText = needed.Count == 0
            ? Loc.F("No needed {0} stations spotted in the last {1} minutes.", modeName, (int)Core.Cluster.ClusterSpots.MaxAge.TotalMinutes)
            : (needed.Count == 1
                ? Loc.F("1 needed {0} station spotted in the last {1} minutes", modeName, (int)Core.Cluster.ClusterSpots.MaxAge.TotalMinutes)
                : Loc.F("{0} needed {1} stations spotted in the last {2} minutes", needed.Count, modeName, (int)Core.Cluster.ClusterSpots.MaxAge.TotalMinutes))
              + (needed.Count > MaxClusterRows ? Loc.F("; the newest {0} are shown.", MaxClusterRows) : ".")
              + Loc.T(" Spots never change who is called; Go to only changes band.");
    }

    /// <summary>Most cluster rows shown.</summary>
    public const int MaxClusterRows = 12;

    /// <summary>Changes to the band of a cluster row (an operator's click). Nothing is sent and nobody is called.</summary>
    [RelayCommand]
    private void GoToCluster(ClusterSpotRowViewModel? row)
    {
        if (row is null || !row.CanGo || Working?.Invoke() is not { } w) return;
        GoToBand?.Invoke(row.Band, w.Mode);
    }

    /// <summary>Days ahead the starting-soon list looks.</summary>
    public const int SoonDays = 14;

    /// <summary>Fills the DXpeditions lists from the calendar, the log and what is heard now. UI thread.</summary>
    public void FillDxpeditions()
    {
        var now = _now();
        DxpeditionsOnAir.Clear();
        DxpeditionsSoon.Clear();
        if (_dxpeditions.Entries.Count == 0)
        {
            DxpeditionText = Loc.T("No DXpedition list yet. It comes from NG3K's announced DX operations (Settings > Who to call turns it on or off).");
            HasDxpeditionsSoon = false;
            return;
        }
        var missing = _summary?.Dxcc.Missing.Select(i => i.Key).ToHashSet(StringComparer.Ordinal) ?? [];
        var unconfirmed = _summary?.Dxcc.Unconfirmed.Select(i => i.Key).ToHashSet(StringComparer.Ordinal) ?? [];
        var heard = HeardNow?.Invoke();
        DxpeditionRowViewModel Row(Core.Dxpeditions.Dxpedition d)
        {
            var key = _countries.Lookup(d.Call)?.Entity.Key;
            var known = key is not null && _summary is not null && !_log().IsEmpty;
            var isNew = known && missing.Contains(key!);
            var need = !known ? string.Empty : isNew ? Loc.T("New DXCC") : unconfirmed.Contains(key!) ? Loc.T("Worked, not confirmed") : Loc.T("Worked");
            var station = heard?.Stations.Where(s => ReferenceEquals(_dxpeditions.Match(s.Call, now), d))
                .OrderByDescending(s => s.LastHeardEndUtc).FirstOrDefault();
            var heardText = station is null ? string.Empty
                : Loc.F("Heard now: {0} on {1}, {2} dB", station.Call, BandPlan.Display(heard!.Value.Band), Report.Format(station.LastSnr));
            var tip = (d.Qsl.Length > 0 ? "QSL " + d.Qsl + "\n" : string.Empty) + d.Info;
            return new DxpeditionRowViewModel(d.Call, d.Entity, Core.Dxpeditions.DxpeditionText.Dates(d, now) + " · " + Core.Dxpeditions.DxpeditionText.When(d, now) + (d.MentionsFt8 ? Loc.T(" · digital") : string.Empty),
                need, isNew, heardText, tip);
        }
        var onAir = _dxpeditions.OnAir(now).Select(Row)
            .OrderByDescending(r => r.IsHeard).ThenByDescending(r => r.NewCountry).ToList();
        foreach (var r in onAir) DxpeditionsOnAir.Add(r);
        foreach (var d in _dxpeditions.StartingSoon(now, SoonDays)) DxpeditionsSoon.Add(Row(d));
        HasDxpeditionsSoon = DxpeditionsSoon.Count > 0;
        var newCount = onAir.Count(r => r.NewCountry);
        DxpeditionText = Loc.F("{0} on the air", onAir.Count) + (newCount > 0 ? Loc.F(", {0} of them new DXCC for you", newCount) : string.Empty)
            + Loc.F(". From NG3K's announced DX operations, read {0} UTC. ", Loc.Date(_dxpeditions.FetchedUtc, "d MMM HH:mm"))
            + Loc.T("Dates and calls are as announced; not every operation runs FT8.");
    }

    /// <summary>Creates the view model.</summary>
    /// <param name="log">The current log index.</param>
    /// <param name="countries">The country file.</param>
    /// <param name="history">Receive history from the decode journal.</param>
    /// <param name="now">UTC now.</param>
    /// <param name="dispatch">Runs an action on the UI thread.</param>
    public AwardsViewModel(Func<LogIndex> log, CountryFile countries, HeardHistoryService history, Func<DateTime> now, Action<Action> dispatch)
    {
        _log = log;
        _countries = countries;
        _history = history;
        _now = now;
        _history.Changed += () => dispatch(FillNeeded);
    }

    /// <summary>Mode choices: "All digital" (the default; PSK and RTTY count beside FT8 and FT4), "All modes", or one mode.</summary>
    public IReadOnlyList<string> ModeChoices { get; } = ModeGroups.Choices;

    /// <summary>The chosen mode; the cards and the needed list count only its contacts.</summary>
    [ObservableProperty]
    public partial string SelectedMode { get; set; } = ModeGroups.AllDigital;

    partial void OnSelectedModeChanged(string value) => Refresh();

    /// <summary>Award program choices: ARRL and CQ, or QRZ.com.</summary>
    public IReadOnlyList<string> ProgramChoices { get; } = [ArrlProgram, QrzProgram];

    /// <summary>The chosen award program; the cards show its awards.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQrz))]
    [NotifyPropertyChangedFor(nameof(IsArrl))]
    public partial string SelectedProgram { get; set; } = ArrlProgram;

    partial void OnSelectedProgramChanged(string value) => Refresh();

    /// <summary>The QRZ.com awards are shown.</summary>
    public bool IsQrz => SelectedProgram == QrzProgram;

    /// <summary>The ARRL and CQ awards are shown (DXCC by band belongs to them).</summary>
    public bool IsArrl => !IsQrz;

    /// <summary>What counts as confirmed for the QRZ awards, and whether the log has QRZ's confirmations at all.</summary>
    [ObservableProperty]
    public partial string QrzNote { get; set; } = string.Empty;

    /// <summary>The QRZ counts from the last refresh, for tests.</summary>
    public QrzAwardSummary? QrzSummary { get; private set; }

    /// <summary>DXCC, WAS, WAZ and VUCC cards, or the QRZ.com award cards.</summary>
    public ObservableCollection<AwardCardViewModel> Cards { get; } = [];

    /// <summary>The key of the card whose details the right side shows.</summary>
    [ObservableProperty]
    public partial string SelectedCardKey { get; set; } = DxccKey;

    partial void OnSelectedCardKeyChanged(string value)
    {
        foreach (var c in Cards) c.IsSelected = c.Key == value;
        if (_filling) return;
        _filling = true;
        // A combo box drops its choice when its items change, and a binding does not pass on the same value twice, so
        // the choice goes through empty to the first one: the combo box shows it rather than nothing.
        var filters = FiltersFor(value).ToList();
        if (!DetailFilters.SequenceEqual(filters)) DetailFilters = filters;
        SelectedDetailFilter = null!;
        SelectedDetailFilter = FirstWithRows(value, filters);
        _filling = false;
        FillNeeded();
    }

    /// <summary>Shows a card's details on the right (a click on the card).</summary>
    [RelayCommand]
    private void SelectCard(AwardCardViewModel? card)
    {
        if (card is not null) SelectedCardKey = card.Key;
    }

    /// <summary>The right side lists countries with when to look (DXCC, DX World), rather than an award's items.</summary>
    public bool IsCountryDetail => SelectedCardKey is DxccKey or DxWorldKey;

    /// <summary>The band choice is shown: DXCC only (DX World is any band).</summary>
    public bool ShowScope => SelectedCardKey == DxccKey;

    /// <summary>The line on where "when to look" comes from is shown: for lists of countries.</summary>
    public bool ShowHistory => IsCountryDetail || SelectedCardKey == "qrz-mrc";

    /// <summary>The title of the right side: "Countries still needed", "WAS", "Master of Radio Communications".</summary>
    [ObservableProperty]
    public partial string DetailTitle { get; set; } = Loc.T("Countries still needed");

    /// <summary>What the details list can show for the selected award: still needed, worked not confirmed, confirmed, everything.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> DetailFilters { get; set; } = [];

    /// <summary>The chosen detail filter.</summary>
    [ObservableProperty]
    public partial string SelectedDetailFilter { get; set; } = ShowNeeded;

    partial void OnSelectedDetailFilterChanged(string value)
    {
        if (_filling) return;
        // The combo box clears its choice when its items change; keep a real one.
        if (!DetailFilters.Contains(value))
        {
            SelectedDetailFilter = DetailFilters.Count > 0 ? DetailFilters[0] : ShowEverything;
            return;
        }
        FillNeeded();
    }

    // The first choice that lists something (WAS with every state worked opens on the ones still waiting for a
    // confirmation), or the first choice when none does.
    private string FirstWithRows(string key, List<string> filters)
    {
        if (_summary is null || key is DxccKey or DxWorldKey) return filters[0];
        var kinds = DetailRows(key).Select(r => r.Kind).ToHashSet();
        return filters.FirstOrDefault(f => f switch
        {
            ShowNeeded => kinds.Contains(KindNeeded),
            ShowUnconfirmed => kinds.Contains(KindUnconfirmed),
            ShowConfirmed => kinds.Contains(KindConfirmed),
            _ => kinds.Count > 0,
        }) ?? filters[0];
    }

    private List<ItemRow> DetailRows(string key) => key == "qrz-mrc" && QrzSummary is not null ? MrcRows(QrzSummary) : ItemRows(key);

    // Awards with a fixed list (states, zones, continents, countries) have things still needed; the others only list
    // what the log has.
    private static IEnumerable<string> FiltersFor(string key) =>
        key is "was" or "waz" or "qrz-us" or "qrz-wca" or "qrz-mrc"
            ? [ShowNeeded, ShowUnconfirmed, ShowConfirmed, ShowEverything]
            : [ShowUnconfirmed, ShowConfirmed, ShowEverything];

    /// <summary>DXCC per band.</summary>
    public ObservableCollection<AwardBandRowViewModel> Bands { get; } = [];

    /// <summary>"2 of 5 bands have 100 countries confirmed (80, 40, 20, 15 and 10 m)."</summary>
    [ObservableProperty]
    public partial string FiveBandText { get; set; } = string.Empty;

    /// <summary>Scope choices for the needed list: "Any band", then each band in the table.</summary>
    public ObservableCollection<string> Scopes { get; } = [AnyBand];

    /// <summary>The chosen scope.</summary>
    [ObservableProperty]
    public partial string SelectedScope { get; set; } = AnyBand;

    /// <summary>Also list countries worked but not confirmed.</summary>
    [ObservableProperty]
    public partial bool IncludeUnconfirmed { get; set; }

    /// <summary>Countries still needed, the ones you hear first.</summary>
    public ObservableCollection<NeededCountryViewModel> Needed { get; } = [];

    /// <summary>"152 countries not worked on any band".</summary>
    [ObservableProperty]
    public partial string NeededText { get; set; } = string.Empty;

    /// <summary>Where the "when to look" hints come from, or that the journal is being read.</summary>
    [ObservableProperty]
    public partial string HistoryText { get; set; } = string.Empty;

    /// <summary>Shown when the log is empty.</summary>
    [ObservableProperty]
    public partial bool LogEmpty { get; set; }

    /// <summary>Recounts from the log, and re-reads the journal in the background when the cached history is old.</summary>
    public void Refresh()
    {
        var index = _log();
        LogEmpty = index.IsEmpty;
        var mode = SelectedMode;
        var contacts = Snapshot(index).Where(c => ModeGroups.Matches(mode, c.ModeKey)).ToList();
        _summary = AwardBuilder.Build(contacts, _countries, index.Source);
        var s = _summary;

        Cards.Clear();
        if (IsQrz)
        {
            QrzSummary = QrzAwardBuilder.Build(contacts, _countries, _now());
            foreach (var card in QrzCards(QrzSummary)) Cards.Add(card);
            QrzNote = QrzSummary.QrzConfirmations > 0
                ? Loc.T("QRZ only credits contacts its own logbook confirms. Confirmed here means confirmed in your QRZ Logbook or by LoTW, because QRZ credits LoTW confirmations once you import them into your QRZ Logbook. Your confirmed-by setting does not apply. Costas shows progress only; you apply on QRZ.com.")
                : Loc.T("Your log has no QRZ Logbook confirmations yet. Costas reads them with QRZ logbook sync, which needs a paid QRZ subscription, so until then only LoTW confirmations count here (QRZ credits them once you import LoTW into your QRZ Logbook). Costas shows progress only; you apply on QRZ.com.");
        }
        else
        {
            QrzSummary = null;
            Cards.Add(Keyed(DxccKey, Card(s.Dxcc, Loc.T("Countries, any band"), "countries", listMissing: false)));
            Cards.Add(Keyed("was", Card(s.Was, Loc.T("Worked All States: the 50 US states"), "states", listMissing: true)));
            Cards.Add(Keyed("waz", Card(s.Waz, Loc.T("Worked All Zones: the 40 CQ zones, from each call's prefix"), "zones", listMissing: true)));
            if (s.Vucc is { } v) Cards.Add(Keyed("vucc", Card(v, Loc.T("Grid squares on 6 m"), "grids", listMissing: false)));
        }
        if (Cards.All(c => c.Key != SelectedCardKey)) SelectedCardKey = Cards[0].Key;
        foreach (var c in Cards) c.IsSelected = c.Key == SelectedCardKey;

        Bands.Clear();
        foreach (var b in s.DxccByBand)
        {
            Bands.Add(new AwardBandRowViewModel(BandPlan.Display(b.Band!), N(b.Worked), N(b.Confirmed), Share(b.Confirmed, b.Goal),
                AwardBuilder.FiveBands.Contains(b.Band!) ? "5-band" : string.Empty));
        }
        FiveBandText = Loc.F("5-band DXCC: {0} of 5 bands have {1} countries confirmed", s.FiveBandConfirmed, AwardBuilder.DxccGoal)
            + (s.FiveBandWorked > s.FiveBandConfirmed ? Loc.F(", {0} have {1} worked.", s.FiveBandWorked, AwardBuilder.DxccGoal) : ".");

        _filling = true;
        var keep = SelectedScope;
        Scopes.Clear();
        Scopes.Add(AnyBand);
        foreach (var b in s.DxccByBand) Scopes.Add(BandPlan.Display(b.Band!));
        SelectedScope = Scopes.Contains(keep) ? keep : AnyBand;
        _filling = false;

        FillNeeded();
        FillDxpeditions();
        FillClusterSpots();
        _ = _history.RefreshIfOlderThan(HeardHistoryService.MaxAge);
    }

    partial void OnSelectedScopeChanged(string value)
    {
        if (!_filling) FillNeeded();
    }

    partial void OnIncludeUnconfirmedChanged(bool value) => FillNeeded();

    /// <summary>
    /// Fills the right side for the selected card: for DXCC and DX World the countries still needed for the scope, the
    /// countries heard most often first; for the other awards that award's items. UI thread.
    /// </summary>
    public void FillNeeded()
    {
        OnPropertyChanged(nameof(IsCountryDetail));
        OnPropertyChanged(nameof(ShowScope));
        OnPropertyChanged(nameof(ShowHistory));
        HistoryText = HistoryLine();
        if (_summary is null) return;
        if (!IsCountryDetail)
        {
            FillItems();
            return;
        }
        var dxWorld = SelectedCardKey == DxWorldKey && QrzSummary is not null;
        DetailTitle = dxWorld ? Loc.T("DX World Award: countries still needed") : Loc.T("Countries still needed");
        var scope = dxWorld || SelectedScope == AnyBand ? null : SelectedScope.Replace(" ", string.Empty, StringComparison.Ordinal);
        var p = dxWorld ? QrzSummary!.DxWorld : scope is null ? _summary.Dxcc : _summary.DxccByBand.FirstOrDefault(b => b.Band == scope) ?? _summary.Dxcc;
        var where = scope is null ? Loc.T("on any band") : Loc.F("on {0}", BandPlan.Display(scope));
        NeededText = (p.Missing.Count == 1 ? Loc.F("1 country not worked {0}", where) : Loc.F("{0} countries not worked {1}", p.Missing.Count, where))
            + (p.Unconfirmed.Count > 0 ? Loc.F(" · {0} worked, not confirmed", p.Unconfirmed.Count) : string.Empty);

        var items = p.Missing.Select(i => (Item: i, Status: Loc.T("not worked")))
            .Concat(IncludeUnconfirmed ? p.Unconfirmed.Select(i => (Item: i, Status: Loc.T("worked, not confirmed"))) : []);
        var rows = items.Select(x =>
            {
                var heard = _history.Current?.For(x.Item.Key);
                var continent = _countries.FindByKey(x.Item.Key)?.Continent;
                var detail = (continent is null ? string.Empty : NeighbourText.Continent(continent) + " · ") + x.Status;
                var when = _history.Describe(x.Item.Key) ?? Loc.T("Not heard in your decodes yet.");
                return (Times: heard?.Times ?? 0, Row: new NeededCountryViewModel(x.Item.Name, detail, when, heard is not null));
            })
            .OrderByDescending(r => r.Times).ThenBy(r => r.Row.Name, StringComparer.Ordinal)
            .Select(r => r.Row);
        Needed.Clear();
        foreach (var r in rows) Needed.Add(r);
    }

    // One row of an award's items: its name, its status (and more), and a longer note on the right.
    private sealed record ItemRow(string Name, string Detail, string When, bool Strong, int Kind);

    private const int KindNeeded = 0, KindUnconfirmed = 1, KindConfirmed = 2;

    /// <summary>Fills the right side with the selected award's items, filtered. UI thread.</summary>
    private void FillItems()
    {
        var card = Cards.FirstOrDefault(c => c.Key == SelectedCardKey);
        DetailTitle = card?.Title ?? string.Empty;
        var rows = DetailRows(SelectedCardKey);
        int needed = rows.Count(r => r.Kind == KindNeeded), unconfirmed = rows.Count(r => r.Kind == KindUnconfirmed), confirmed = rows.Count(r => r.Kind == KindConfirmed);
        var shown = SelectedDetailFilter switch
        {
            ShowNeeded => rows.Where(r => r.Kind == KindNeeded),
            ShowUnconfirmed => rows.Where(r => r.Kind == KindUnconfirmed),
            ShowConfirmed => rows.Where(r => r.Kind == KindConfirmed),
            // A Master of Radio Communications country confirmed on one band and waiting on another is listed once.
            _ => SelectedCardKey == "qrz-mrc" ? rows.DistinctBy(r => r.Name) : rows,
        };
        var list = shown.ToList();
        var counts = new List<string>();
        if (DetailFilters.Contains(ShowNeeded)) counts.Add(Loc.F("{0} still needed", N(needed)));
        counts.Add(Loc.F("{0} worked, not confirmed", N(unconfirmed)));
        counts.Add(Loc.F("{0} confirmed", N(confirmed)));
        NeededText = string.Join(" · ", counts)
            + (list.Count > MaxDetailRows ? Loc.F(" · the first {0} are listed", MaxDetailRows) : string.Empty)
            + (list.Count == 0 ? Loc.T(" · nothing to list here") : string.Empty);
        Needed.Clear();
        foreach (var r in list.Take(MaxDetailRows)) Needed.Add(new NeededCountryViewModel(r.Name, r.Detail, r.When, r.Strong));
    }

    private List<ItemRow> ItemRows(string key)
    {
        var s = _summary!;
        var q = QrzSummary;
        var (missing, unconfirmed, confirmed) = key switch
        {
            "was" => Lists(s.Was),
            "waz" => Lists(s.Waz),
            "vucc" when s.Vucc is { } v => Lists(v),
            "qrz-grid" when q is not null => Lists(q.GridSquared),
            "qrz-us" when q is not null => Lists(q.UnitedStates),
            "qrz-county" when q is not null => ([], q.Counties.Unconfirmed, q.Counties.ConfirmedItems),
            "qrz-wca" when q is not null => Lists(q.Continents),
            "qrz-30" when q is not null => Lists(q.ThirtyYears),
            "qrz-friend" when q is not null => Lists(q.Friendship),
            "qrz-12" when q is not null => ([], q.TwelveDays.Unconfirmed, q.TwelveDays.ConfirmedItems),
            "qrz-250" when q is not null && q.Usa250 is { } u => Lists(u),
            _ => ([], [], []),
        };
        // The two QRZ-only awards wait on a QRZ Logbook confirmation, not on any confirmation.
        var waiting = key is "qrz-30" or "qrz-friend" ? Loc.T("not confirmed on QRZ") : Loc.T("worked, not confirmed");
        // Everything lists what is still needed first, then what waits for a confirmation, then what is done.
        return missing.Select(i => new ItemRow(i.Name, Loc.T("not worked"), string.Empty, true, KindNeeded))
            .Concat(unconfirmed.Select(i => new ItemRow(i.Name, waiting, string.Empty, true, KindUnconfirmed)))
            .Concat(confirmed.Select(i => new ItemRow(i.Name, Loc.T("confirmed"), string.Empty, false, KindConfirmed)))
            .ToList();
    }

    private static (IReadOnlyList<AwardItem> Missing, IReadOnlyList<AwardItem> Unconfirmed, IReadOnlyList<AwardItem> Confirmed) Lists(AwardProgress p) =>
        (p.Total is null ? [] : p.Missing, p.Unconfirmed, p.ConfirmedItems);

    // Master of Radio Communications: one row per country of the six continents. Not worked: with when to look. Worked:
    // the bands it is confirmed and still unconfirmed on. A country with both is listed under each of those filters.
    private List<ItemRow> MrcRows(QrzAwardSummary q)
    {
        var rows = new List<ItemRow>();
        foreach (var region in q.MasterOfRadio)
        {
            var continent = NeighbourText.Continent(region.Continent);
            // A continent already reached needs nothing more, so its unworked countries are not "still needed".
            foreach (var e in region.Reached ? [] : region.NotWorked)
            {
                var when = _history.Describe(e.Key) ?? Loc.T("Not heard in your decodes yet.");
                rows.Add(new ItemRow(e.Name, continent + " · " + Loc.T("not worked"), when, _history.Current?.For(e.Key) is not null, KindNeeded));
            }
            foreach (var g in region.Credits.GroupBy(c => c.EntityKey))
            {
                var name = g.First().EntityName;
                var yes = g.Where(c => c.Confirmed).Select(c => BandPlan.Display(c.Band)).ToList();
                var no = g.Where(c => !c.Confirmed).Select(c => BandPlan.Display(c.Band)).ToList();
                var when = (yes.Count > 0 ? Loc.F("Confirmed on {0}", string.Join(", ", yes)) : string.Empty)
                    + (yes.Count > 0 && no.Count > 0 ? " · " : string.Empty)
                    + (no.Count > 0 ? Loc.F("Worked, not confirmed on {0}", string.Join(", ", no)) : string.Empty);
                var credits = g.Count() == 1 ? Loc.T("1 credit") : Loc.F("{0} credits", g.Count());
                if (no.Count > 0) rows.Add(new ItemRow(name, continent + " · " + credits, when, true, KindUnconfirmed));
                if (yes.Count > 0) rows.Add(new ItemRow(name, continent + " · " + credits, when, false, KindConfirmed));
            }
        }
        return rows;
    }

    // The session adds a just-logged contact to the index from its own thread; copy again if that happens mid-copy.
    private static List<LogContact> Snapshot(LogIndex index)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return index.Contacts.ToList();
            }
            catch (InvalidOperationException) when (attempt < 3)
            {
            }
        }
    }

    private string HistoryLine()
    {
        if (_history.Reading) return Loc.T("Reading your decode journal for when you hear each country…");
        if (_history.Error is { } e) return e;
        if (_history.Current is not { } h) return string.Empty;
        if (h.Countries == 0) return Loc.T("Your decode journal has no decodes yet, so there is nothing to say about when you hear each country.");
        var at = _history.ReadUtc is { } t ? t.ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC" : string.Empty;
        return Loc.F("When you hear each country comes from {0} decodes in your journal, read at {1}. ", N((int)Math.Min(int.MaxValue, h.Decodes)), at)
            + Loc.T("A time is an hour in which you decoded that country on one band.");
    }

    private static AwardCardViewModel Card(AwardProgress p, string about, string noun, bool listMissing)
    {
        var headline = Loc.F("{0} worked · {1} confirmed", N(p.Worked), N(p.Confirmed));
        var goal = Loc.F("{0} confirmed for the award", p.Goal) + (p.Total is { } t ? Loc.F(" · {0} in all", t) : string.Empty) + (p.Reached ? Loc.T(" · reached") : string.Empty);
        string missing = string.Empty, tip = string.Empty, unconfirmed = string.Empty;
        if (listMissing && p.Total is not null)
        {
            if (p.Missing.Count > 0)
            {
                missing = Loc.F("Still needed ({0}): ", p.Missing.Count) + string.Join(", ", p.Missing.Select(ShortName));
                tip = string.Join("\n", p.Missing.Select(i => i.Name));
            }
            else missing = Loc.F("Every one of the {0} worked.", noun);
            if (p.Unconfirmed.Count > 0) unconfirmed = Loc.T("Worked, not confirmed yet: ") + string.Join(", ", p.Unconfirmed.Select(ShortName));
        }
        return new AwardCardViewModel(p.Title, about, headline, goal, Share(p.Confirmed, p.Goal), Share(p.Worked, p.Goal), missing, tip, unconfirmed);
    }

    private static IEnumerable<AwardCardViewModel> QrzCards(QrzAwardSummary q)
    {
        yield return Keyed(DxWorldKey, Card(q.DxWorld, Loc.T("100 DXCC countries, any band. Deleted countries are not in the country file, so they are not counted."), "countries", listMissing: false));
        yield return Keyed("qrz-grid", Card(q.GridSquared, Loc.T("100 grid squares (four characters), any band"), "grids", listMissing: false));
        yield return Keyed("qrz-us", Card(q.UnitedStates, Loc.T("The 50 US states; a contact with the District of Columbia counts as Maryland"), "states", listMissing: true));
        yield return Keyed("qrz-county", CountyCard(q.Counties));
        yield return Keyed("qrz-wca", Card(q.Continents, Loc.T("A confirmed contact on each of the six continents"), "continents", listMissing: true));
        yield return Keyed("qrz-mrc", MrcCard(q));
        yield return Keyed("qrz-30", QrzCountCard(q.ThirtyYears, Loc.T("30 contacts confirmed in both stations' QRZ Logbooks. LoTW confirmations do not count for this one.")));
        yield return Keyed("qrz-friend", QrzCountCard(q.Friendship, Loc.T("25 contacts confirmed in both stations' QRZ Logbooks. LoTW confirmations do not count for this one.")));
        yield return Keyed("qrz-12", TwelveDaysCard(q.TwelveDays));
        if (q.Usa250 is { } u)
        {
            yield return Keyed("qrz-250", new AwardCardViewModel(u.Title,
                Loc.F("{0} stations in the US, Alaska, Hawaii, Puerto Rico, the US Virgin Islands, Guam or American Samoa, worked in {1}. Each station counts once per band.", u.Goal, QrzAwardBuilder.Usa250Year),
                Loc.F("{0} worked · {1} confirmed", N(u.Worked), N(u.Confirmed)),
                Loc.F("{0} confirmed for the award", u.Goal) + (u.Reached ? Loc.T(" · reached") : string.Empty),
                Share(u.Confirmed, u.Goal), Share(u.Worked, u.Goal), string.Empty, string.Empty, string.Empty));
        }
    }

    private static AwardCardViewModel Keyed(string key, AwardCardViewModel card)
    {
        card.Key = key;
        return card;
    }

    private static AwardCardViewModel CountyCard(CountyProgress p)
    {
        var goal = p.Reached
            ? Loc.F("Award reached · next endorsement at {0} counties", p.Goal) + (p.Confirmed >= p.Goal ? Loc.T(" · reached") : string.Empty)
            : Loc.F("{0} confirmed for the award", p.Goal);
        var missing = p.UsContactsWithoutCounty == 0 ? string.Empty
            : p.UsContactsWithoutCounty == 1
                ? Loc.T("1 US contact has no county in your log, so it cannot count. QRZ fills counties in, and they reach Costas with QRZ logbook sync.")
                : Loc.F("{0} US contacts have no county in your log, so they cannot count. QRZ fills counties in, and they reach Costas with QRZ logbook sync.", N(p.UsContactsWithoutCounty));
        return new AwardCardViewModel("United States Counties Award", Loc.T("100 US counties; endorsements at 250, 500, 1000, 1500, 2000, 2500 and 3000. FT8 does not send counties, so they come from your log."),
            Loc.F("{0} worked · {1} confirmed", N(p.Worked), N(p.Confirmed)), goal, Share(p.Confirmed, p.Goal), Share(p.Worked, p.Goal),
            missing, string.Empty, string.Empty);
    }

    private static AwardCardViewModel MrcCard(QrzAwardSummary q)
    {
        var regions = q.MasterOfRadio;
        var goals = regions.Sum(r => r.Goal);
        var reached = regions.Count(r => r.Reached);
        var lines = string.Join(" · ", regions.Select(r => Loc.F("{0} {1} of {2}", NeighbourText.Continent(r.Continent), N(r.Confirmed), r.Goal)
            + (r.Reached ? " ✓" : string.Empty)));
        var tip = string.Join("\n", regions.Select(r => Loc.F("{0}: {1} credits worked, {2} confirmed, {3} needed", NeighbourText.Continent(r.Continent), N(r.Worked), N(r.Confirmed), r.Goal)));
        var bonus = Loc.F("Bonus contacts: UN HQ (4U1UN) {0} · ITU HQ (4U1ITU) {1}", Status(q.UnHq), Status(q.ItuHq));
        return new AwardCardViewModel("Master of Radio Communications",
            Loc.T("One award per continent. A credit is one country of that continent on one band. Deleted countries also count on QRZ but are not in the country file."),
            Loc.F("{0} of 6 continents reached", reached), Loc.T("Confirmed credits for each continent:"),
            Share(regions.Sum(r => Math.Min(r.Confirmed, r.Goal)), goals), Share(regions.Sum(r => Math.Min(r.Worked, r.Goal)), goals),
            lines, tip, bonus);
    }

    private static string Status(AwardItemStatus s) => s switch
    {
        AwardItemStatus.Confirmed => Loc.T("confirmed"),
        AwardItemStatus.Worked => Loc.T("worked, not confirmed"),
        _ => Loc.T("not worked"),
    };

    private static AwardCardViewModel QrzCountCard(AwardProgress p, string about) =>
        new(p.Title, about, Loc.F("{0} logged · {1} confirmed on QRZ", N(p.Worked), N(p.Confirmed)),
            Loc.F("{0} confirmed for the award", p.Goal) + (p.Reached ? Loc.T(" · reached") : string.Empty),
            Share(p.Confirmed, p.Goal), Share(p.Worked, p.Goal), string.Empty, string.Empty, string.Empty);

    private static AwardCardViewModel TwelveDaysCard(TwelveDaysProgress t)
    {
        var last = t.EndUtc.AddDays(-1);
        var about = Loc.F("A confirmed contact on {0} different UTC days between {1} and {2}", QrzAwardBuilder.TwelveDaysGoal,
                Loc.Date(t.StartUtc, "d MMM yyyy"), Loc.Date(last, "d MMM yyyy"))
            + (t.InSeason ? "." : Loc.T(". This season has ended; the next starts on 1 December."));
        return new AwardCardViewModel(string.Create(CultureInfo.InvariantCulture, $"12 Days of QRZ ({t.Edition})"), about,
            t.WorkedDays == 1 ? Loc.F("1 day worked · {0} confirmed", t.ConfirmedDays) : Loc.F("{0} days worked · {1} confirmed", t.WorkedDays, t.ConfirmedDays),
            Loc.F("{0} confirmed days for the award", QrzAwardBuilder.TwelveDaysGoal) + (t.Reached ? Loc.T(" · reached") : string.Empty),
            Share(t.ConfirmedDays, QrzAwardBuilder.TwelveDaysGoal), Share(t.WorkedDays, QrzAwardBuilder.TwelveDaysGoal), string.Empty, string.Empty, string.Empty);
    }

    // Zones are listed by number on the card ("23"); their full names are in the tooltip.
    private static string ShortName(AwardItem i) => i.Name.StartsWith("Zone ", StringComparison.Ordinal) ? i.Key : i.Name;

    private static double Share(int n, int goal) => goal <= 0 ? 0 : Math.Min(1.0, (double)n / goal);

    private static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
}
