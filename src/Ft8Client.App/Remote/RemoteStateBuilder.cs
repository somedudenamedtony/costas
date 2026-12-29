// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using Ft8Client.App.Engine;
using Ft8Client.App.ViewModels;
using Ft8Client.Core;
using Ft8Client.Core.Bands;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Geo;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Messages;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Neighbours;
using Ft8Client.Core.Services;
using Ft8Client.Core.Stations;
using Ft8Client.Core.Time;
using Ft8Client.Core.Transmit;
using Ft8Client.Core.Wspr;

namespace Ft8Client.App.Remote;

/// <summary>Turns a session snapshot into what the phone shows, using the same wording as the Operate view.</summary>
public static class RemoteStateBuilder
{
    /// <summary>Most rows of Next in line sent to the phone.</summary>
    public const int MaxLine = 8;

    /// <summary>Most rows of Repeats and of Watching sent to the phone, as on the Operate view.</summary>
    public const int MaxRows = 8;

    /// <summary>Conversation lines sent to the phone.</summary>
    public const int MaxConversation = 6;

    /// <summary>Most band activity lines sent to the phone.</summary>
    public const int MaxDecodes = 60;

    /// <summary>Signals in the phone's WSPR list.</summary>
    public const int MaxWsprRows = 40;

    /// <summary>Most of tonight's contacts and of who-hears-me reports sent to the phone.</summary>
    public const int MaxRecent = 20;

    /// <summary>Builds the phone's state.</summary>
    /// <param name="s">The snapshot.</param>
    /// <param name="nowUtc">Now.</param>
    /// <param name="ctx">The log, QRZ, country file and bands.</param>
    /// <param name="control">"you", "desk" or "other".</param>
    /// <param name="viewing">The station this phone has open, or null.</param>
    public static RemoteState Build(SessionSnapshot s, DateTime nowUtc, RemoteContext ctx, string control, string? viewing)
    {
        var units = ctx.Units;
        var radio = s.Services.TryGetValue(ServiceNames.Radio, out var r) ? r : ServiceStatus.Off("Not started");
        var decoder = s.Services.TryGetValue(ServiceNames.Decoder, out var d) ? d : ServiceStatus.Off("Not started");
        var clock = s.ClockOffsetSeconds is { } o ? $"Clock {o.ToString("+0.0;-0.0", CultureInfo.InvariantCulture)} s" : "Clock not checked yet";
        var decoderText = decoder.Health == ServiceHealth.Ok ? "Decoder ok" : $"Decoder: {decoder.Message}";
        var inContact = s.Contact is { Outcome: ContactOutcome.InProgress };
        var log = ctx.Log();
        var band = BandPlan.Display(s.Band);

        // Same countdown as the contact card: to the slot boundary, the whole slot a transmission went out in counting as transmit.
        // A keyboard mode has no slots: a zero length hides the countdown.
        var slotted = ModeInfo.HasSlots(s.Mode);
        var slotLen = slotted ? ModeInfo.SlotLength(s.Mode) : TimeSpan.Zero;
        var into = slotted ? nowUtc - SlotMath.SlotStart(nowUtc, s.Mode) : TimeSpan.Zero;
        var (meter, meterTip, meterKind) = TxMeterText.Warning(s.TxMeters);
        var marked = s.CallWhenFree.ToHashSet(StringComparer.Ordinal);
        var queue = CallNextQueue(s);
        var summary = s.Summary is null ? null : new SummaryViewModel(s.Summary, s.LogIsEmpty, ModeInfo.IsKeyboard(s.Mode) ? s.Activity : null);

        return new RemoteState
        {
            MyCall = s.MyCall,
            Frequency = $"{(s.DialHz / 1e6).ToString("0.000", CultureInfo.InvariantCulture)} · {band} {ModeInfo.Name(s.Mode)}",
            Utc = nowUtc.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            RadioOk = radio.Health == ServiceHealth.Ok,
            Radio = radio.Message,
            Health = $"{clock} · {decoderText}",
            Transmitting = s.Transmitting,
            OnAir = s.TransmittingMessage,
            CallingCq = s.CallingCq,
            CqListening = s.CqListening,
            Fault = s.Fault,
            Quiet = s.Quiet?.Text,
            QuietGo = s.Transmitting ? null : s.Quiet?.GoToText,
            Hunt = ctx.Hunt(),
            Control = control,
            Contact = s.Contact is null ? null : Contact(ContactPanelViewModel.For(s.Contact, s, nowUtc, units, ctx.QrzName(s.Contact.DxCall)))
                with { Map = ContactMap(s.Contact, s, nowUtc, ctx) },
            Macros = slotted ? [] : [.. s.Macros.Select(m => new RemoteMacro(m.Key, $"F{m.Key} {m.Label}", m.Text, m.Key == s.NextMacro))],
            Conversation = [.. s.Conversation.TakeLast(MaxConversation)
                .Select(l => new RemoteLine(l.Utc.ToString("HH:mm:ss", CultureInfo.InvariantCulture), l.Who, l.Text, l.Mine))],
            Callers = [.. s.Waiting.Select(w => Caller(w, s, inContact))],
            AutoCall = s.AutoCall,
            CallWhenFreeArmed = s.CallWhenFree.Count > 0,
            CanAutoCall = slotted,
            Pinned = [.. s.Rank.Following.Select(f => Pinned(f, s, nowUtc, units, marked, inContact, queue))],
            Line = [.. OperateViewModel.WithoutContact(s.Rank.Line, inContact ? s.Contact!.DxCall : null).Take(MaxLine).Select(x => Row(new StationRowViewModel(x, 0, units, nowUtc, log?.LastContactWith(x.Station.Call), band: s.Band), s, queue))],
            Band = s.Band,
            Mode = ModeInfo.Name(s.Mode),
            Bands = [.. ctx.Bands(s.Mode).Select(b => new RemoteBand(b, BandPlan.Display(b)))],
            Modes = Modes(s.Mode, ctx),
            CanChangeBand = !s.Transmitting,
            SlotLabel = s.InTransmitSlot(nowUtc) ? "Transmitting" : "Receiving",
            SlotIntoMs = (int)Math.Clamp(into.TotalMilliseconds, 0, slotLen.TotalMilliseconds),
            SlotLengthMs = (int)slotLen.TotalMilliseconds,
            Offset = (s.TxOffsetAuto ? string.Empty : "Manual · ") + TxOffsetPicker.Describe(new TxOffsetChoice(s.TxOffsetHz, s.TxOffsetClear)),
            OffsetHz = s.TxOffsetHz,
            OffsetAuto = s.TxOffsetAuto,
            Meter = meter,
            MeterTip = meterTip,
            MeterCritical = meterKind == TextKind.Critical,
            Services = Services(s),
            Summary = summary is null ? null : new RemoteSummary(summary.Title, summary.StationsHeard, summary.Countries, summary.CallingCq, summary.YouNeed, summary.Caption),
            ShowRepeats = ctx.ShowRepeats,
            Repeats = !ctx.ShowRepeats ? [] : [.. OperateViewModel.WithoutContact(OperateViewModel.RepeatOrder(s.Rank.Worked), inContact ? s.Contact!.DxCall : null).Take(MaxRows).Select(x => Repeat(new RepeatRowViewModel(x, log?.LastContactWith(x.Station.Call),
                log?.ContactsWith(x.Station.Call).Count ?? 0, units, nowUtc), s, queue))],
            // A station marked Call when free stays listed past the row limit, so its mark can always be seen and cancelled.
            Watching = [.. s.Rank.Watching.Where((w, i) => i < MaxRows || marked.Contains(w.Station.Call))
                .Select(x => new WatchRowViewModel(x, nowUtc, units, marked.Contains(x.Station.Call), s.Band, s.CallBusyStations))
                .Select(x => new RemoteWatch(x.Call, x.Where, x.Why, x.Reason, x.CallWhenFree, x.ShowCall ? x.CallText : string.Empty))],
            Signal = Signal(s, nowUtc, ctx, log, band),
            TonightTitle = $"Worked this session · {s.Tonight.Count}",
            Tonight = [.. s.Tonight.OrderByDescending(t => t.TimeUtc).Take(MaxRecent).Select(t => new RemoteTonight(t.Call,
                StationText.Place(ctx.Countries?.Lookup(t.Call), null), $"{BandPlan.Display(t.Band)} {t.ModeKey}", StationText.Need(t.Need, t.Band), OperateViewModel.Hm(t.TimeUtc)))],
            Logged = Logged(s.LastLogged, nowUtc),
            Decodes = Decodes(s),
            Details = viewing is null ? null : Details(viewing, s, nowUtc, ctx, log, inContact),
            Wspr = s.Wspr is { } w ? Wspr(w, s, nowUtc, units) : null,
        };
    }

    // The WSPR card: the same lines as the desk screen, and the newest signals heard.
    private static RemoteWspr Wspr(WsprView w, SessionSnapshot s, DateTime nowUtc, DistanceUnit units)
    {
        var b = w.Beacon;
        var left = w.NextSlotUtc - nowUtc;
        return new RemoteWspr(b.On, WsprViewModel.StatusText(b, s.Transmitting), (int)Math.Max(0, Math.Ceiling(left.TotalSeconds)),
            b is { On: true, PresenceEndsUtc: { } end } ? (int)Math.Max(0, Math.Ceiling((end - nowUtc).TotalSeconds)) : null,
            WsprViewModel.PowerText(b), WsprViewModel.WarningText(b), w.DecoderState,
            s.Services.TryGetValue(ServiceNames.Wsprnet, out var up) ? up.Message : "WSPRnet off",
            [.. w.Recent.Take(MaxWsprRows).Select(h => WsprRow(h, units))],
            s.Transmitting, s.Band, $"{(s.DialHz / 1e6).ToString("0.0000", CultureInfo.InvariantCulture)} MHz", b.LastMessage,
            w.LastSlotUtc?.ToString("HH:mm", CultureInfo.InvariantCulture), w.LastSlotCount, Farthest(w.Recent, units));
    }

    private static RemoteWsprSpot WsprRow(WsprHeardSpot h, DistanceUnit units) =>
        new(h.Spot.SlotStartUtc.ToString("HH:mm", CultureInfo.InvariantCulture), h.Spot.Callsign, h.Spot.Grid ?? string.Empty,
            h.Spot.Snr.ToString(CultureInfo.InvariantCulture), h.DistanceKm is { } km ? StationText.Distance(km, units) : string.Empty,
            h.Spot.AudioHz.ToString("N0", CultureInfo.InvariantCulture), h.Spot.PowerDbm.ToString(CultureInfo.InvariantCulture),
            BandPlan.BandOf(h.Spot.DialHz) is { } band ? BandPlan.Display(band) : string.Empty);

    private static string? Farthest(IReadOnlyList<WsprHeardSpot> heard, DistanceUnit units)
    {
        var best = heard.Take(MaxWsprRows).Where(h => h.DistanceKm is not null).MaxBy(h => h.DistanceKm);
        return best is null ? null : $"{best.Spot.Callsign}{(best.Spot.Grid is { } g ? " " + g : string.Empty)} · {StationText.Distance(best.DistanceKm!.Value, units)}";
    }

    // A Pinned row, with the same wording as the Operate view's.
    // Queue shows on it during a contact, as at the desk, when it can be called now.
    private static RemotePinned Pinned(RankedStation f, SessionSnapshot s, DateTime nowUtc, DistanceUnit units, HashSet<string> marked, bool inContact,
                                       CallNextState q)
    {
        var x = new FollowRowViewModel(f, nowUtc, units, marked.Contains(f.Station.Call), s.FollowedQuiet.Contains(f.Station.Call, StringComparer.Ordinal),
            s.Band, s.Pileups.GetValueOrDefault(Callsign.Normalize(f.Station.Call)), inContact ? s.Contact!.DxCall : null, s.CallBusyStations);
        x.SetCallNext(q.InContact is not null, q.Queued.Contains(Callsign.Normalize(x.Call)));
        return new RemotePinned(x.Call, x.Where, x.Why, x.Status, x.Db, x.LastHeard, x.ShowCall ? x.CallText : string.Empty,
            x.CanMarkFree, x.CallWhenFree) { Calling = x.Callers, InContact = x.IsInContact, Next = !x.ShowQueue ? string.Empty : x.Queued ? "queued" : "next" };
    }

    // What Call next needs for the rows, as the Operate view works it out: the station in contact (FT8 or FT4 only, and not
    // after the first Esc, when Call switches at once), and
    // the stations queued (Call when free marks and callers to answer after this contact).
    private sealed record CallNextState(string? InContact, HashSet<string> Queued);

    private static CallNextState CallNextQueue(SessionSnapshot s) => new(
        s.Contact is { Outcome: ContactOutcome.InProgress, Held: false } c && ModeInfo.IsSlotted(s.Mode) ? c.DxCall : null,
        [.. s.CallWhenFree.Select(Callsign.Normalize), .. s.Waiting.Where(w => w.AnswerAfter).Select(w => Callsign.Normalize(w.Call))]);

    private static string NextOf(CallNextState q, string call, bool queued) =>
        q.InContact is null || Callsign.EqualsCall(q.InContact, call) ? string.Empty : queued ? "queued" : "next";

    // Rows carry the pileup on each station ("3 calling"), as the desk's call-list rows do.
    private static RemoteStation Row(StationRowViewModel x, SessionSnapshot s, CallNextState q)
    {
        x.UpdateCallers(s.Pileups.GetValueOrDefault(Callsign.Normalize(x.Call)));
        var next = NextOf(q, x.Call, q.Queued.Contains(Callsign.Normalize(x.Call)));
        x.SetCallNext(next.Length > 0, next == "queued");
        return new(x.Call, x.Where, x.Why, x.DoingNow, x.Db, x.CallText, x.HearsYou, x.Chance, x.LastHeard, x.LastWorked, x.ChanceReason)
            { Calling = x.Callers, Fox = x.IsFox, Next = next };
    }

    private static RemoteStation Repeat(RepeatRowViewModel x, SessionSnapshot s, CallNextState q)
    {
        x.UpdateCallers(s.Pileups.GetValueOrDefault(Callsign.Normalize(x.Call)));
        var next = NextOf(q, x.Call, q.Queued.Contains(Callsign.Normalize(x.Call)));
        x.SetCallNext(next.Length > 0, next == "queued");
        // A station that cannot be called now has no Call button; during a contact it can still be queued, and is called
        // once it is free.
        return new(x.Call, x.Where, x.Why, x.DoingNow, x.Db, x.CanCall ? x.CallText : string.Empty, x.HearsYou, x.Chance, x.LastHeard, x.LastWorked,
            x.ChanceReason) { Calling = x.Callers, Fox = x.IsFox, Next = next };
    }

    // The modes the desk's mode menu offers that have frequencies in the table, and always the one in use.
    private static IReadOnlyList<string> Modes(Mode current, RemoteContext ctx) =>
        [.. ModeInfo.Operable.Where(m => m == current || ctx.Bands(m).Count > 0).Select(ModeInfo.Name)];

    // Band activity, newest first, each line with what the station list knows about its sender (why I need it), as the
    // desk's Raw decodes shows it.
    private static IReadOnlyList<RemoteDecode> Decodes(SessionSnapshot s)
    {
        var stations = new Dictionary<string, RankedStation>(StringComparer.Ordinal);
        foreach (var r in s.Rank.Following.Concat(s.Rank.Line).Concat(s.Rank.Watching).Concat(s.Rank.Worked).Concat(s.Rank.CallingMe))
            stations.TryAdd(r.Station.Call, r);
        var keyboard = ModeInfo.IsKeyboard(s.Mode);
        return [.. s.RawDecodes.Reverse().Take(MaxDecodes).Select(l => Decode(l, stations, keyboard, s.Band))];
    }

    private static RemoteDecode Decode(RawDecodeLine l, Dictionary<string, RankedStation> stations, bool keyboard, string band)
    {
        var sender = !l.Transmitted && l.Message.SenderCall is { } c && stations.TryGetValue(c, out var st) ? st : null;
        var x = new RawLineViewModel(l, sender: sender, keyboard: keyboard, band: band);
        var kind = x.Kind switch
        {
            TextKind.Critical => "me",
            TextKind.Accent => "cq",
            TextKind.Secondary => "tx",
            _ => string.Empty,
        };
        return new RemoteDecode(x.Utc, x.Db, x.Dt, x.Hz, x.Message, x.Country, kind, l.Transmitted ? null : x.Sender)
        {
            Need = x.Need,
            Needed = sender?.Need.Tag is NeedTag.NewCountry or NeedTag.NewBand or NeedTag.NewGrid,
        };
    }

    // QRZ, PSK Reporter and audio, only when one is not working: the phone has no room for a services panel.
    private static string Services(SessionSnapshot s)
    {
        var parts = new List<string>();
        foreach (var (key, name) in new[] { (ServiceNames.Audio, "Audio"), (ServiceNames.Qrz, "QRZ"), (ServiceNames.Eqsl, "eQSL"), (ServiceNames.Psk, "PSK Reporter"), (ServiceNames.Rbn, "RBN") })
        {
            if (s.Services.TryGetValue(key, out var st) && st.Health is ServiceHealth.Down or ServiceHealth.Degraded) parts.Add($"{name}: {st.Message}");
        }
        return string.Join(" · ", parts);
    }

    // Same figures as "Your signal" on the Operate view.
    private static RemoteLogged? Logged(LoggedContact? c, DateTime now)
    {
        var left = c is null ? TimeSpan.Zero : c.LoggedUtc + LoggedNoticeViewModel.ShowFor - now;
        return c is null || left <= TimeSpan.Zero ? null
            : new RemoteLogged(c.Id, c.Call, StationText.Need(c.Need, c.Band), string.Join(" · ", new[] { LoggedNoticeViewModel.ReportsOf(c, withTime: false), c.Place,
                LoggedNoticeViewModel.PowerOf(c) }
                .Where(x => x.Length > 0)), (int)left.TotalMilliseconds);
    }

    private static RemoteSignal Signal(SessionSnapshot s, DateTime now, RemoteContext ctx, LogIndex? log, string band)
    {
        var source = SignalSourceText.For(s.Services, now);
        var points = ctx.Countries is null
            ? []
            : ReachPoint.From(s.Reports, now, TimeSpan.FromMinutes(15), s.MyGrid, ctx.Countries, log ?? LogIndex.Empty, s.Band, ModeInfo.Name(s.Mode));
        var countries = points.Select(x => x.EntityKey).Where(k => k is not null).Distinct().Count();
        var far = points.MaxBy(x => x.Km);
        var best = points.MaxBy(x => x.Snr);
        return new RemoteSignal($"Your signal on {band}",
            points.Count == 0 ? "No reports yet. Reports appear a few minutes after you transmit." : $"{points.Count} stations in {countries} countries heard you in the last 15 minutes.",
            source,
            far is null ? "—" : $"{far.Call} · {StationText.Distance(far.Km, ctx.Units)}",
            best is null ? "—" : $"{Report.Format(best.Snr)} from {best.Call}",
            NeighbourText.Headline(s.Neighbours),
            [.. points.OrderByDescending(x => x.TimeUtc).Take(MaxRecent).Select(x => new RemoteReport(x.Call, x.Where, Report.Format(x.Snr), StationText.ShortAgo(now - x.TimeUtc)))])
        {
            History = s.ReceptionHistory,
            Heard = points.Count,
        };
    }

    // The Operate view's details flyout, plus a button that does what Call or Answer would do for this station there.
    private static RemoteDetails Details(string call, SessionSnapshot s, DateTime now, RemoteContext ctx, LogIndex? log, bool inContact)
    {
        var station = s.Stations.FirstOrDefault(x => Callsign.EqualsCall(x.Call, call));
        var v = StationDetailsViewModel.From(call, station, ctx.QrzLookup(call), log, ctx.Units, now, ctx.QrzName(call),
            s.Pileups.GetValueOrDefault(Callsign.Normalize(call)), s.TxOffsetHz, s.Mode, ctx.MostWantedRank(station?.EntityKey));
        var ranked = s.Rank.Line.Concat(s.Rank.CallingMe).Concat(s.Rank.Worked).Concat(s.Rank.Watching)
            .FirstOrDefault(x => Callsign.EqualsCall(x.Station.Call, call));
        var waiting = s.Waiting.FirstOrDefault(w => Callsign.EqualsCall(w.Call, call));
        var caller = waiting is null ? null : Caller(waiting, s, inContact);
        var inThisContact = inContact && Callsign.EqualsCall(s.Contact!.DxCall, call);
        var (button, command) = inThisContact ? (string.Empty, "call")
            : caller is not null ? (caller.Button, caller.Command)
            : ranked is { Callable: true } ? ("Call", "call")
            : (string.Empty, "call");
        return new RemoteDetails
        {
            Call = v.Call,
            Name = v.Name,
            Location = v.Location,
            County = v.County,
            Grid = v.Grid,
            Bearing = v.Bearing,
            LocalTime = v.LocalTime,
            LicenseClass = v.LicenseClass,
            Qsl = v.Qsl,
            Zones = v.Zones,
            Rarity = v.Rarity,
            LookupNote = v.LookupNote,
            Need = ranked is null ? string.Empty : StationText.Need(ranked.Need.Tag, s.Band),
            Heard = station is null ? string.Empty
                : $"{StationText.DoingNow(station)} · {Report.Format(station.LastSnr)} dB · {StationText.Ago(now - station.LastHeardEndUtc)}",
            Pileup = v.PileupHeadline,
            Past = v.Past,
            Button = button,
            Command = command,
            Pinned = s.Followed.Any(c => Callsign.EqualsCall(c, call)),
            CanPin = station is not null || s.Followed.Any(c => Callsign.EqualsCall(c, call)),
        };
    }

    // Once Call when free is set from the busy card, the phone says so under the reason, where the desk shows it beside the buttons.
    private static RemoteContact Contact(ContactPanelViewModel c) => new(c.Caption, c.Call, c.Need,
        c.WhenFreeSet ? $"{c.Subline} {c.WhenFreeText}." : c.Subline, c.Sent, c.Received, c.Active, c.CanLogNow,
        [.. c.Steps.Select(x => new RemoteStep(x.Index, x.Mine, x.Who, x.Time, x.Message, x.Status, Look(x.Look), x.CanJump))])
    {
        Hound = c.HoundMode,
        HoundLine = c.HoundLine,
        HoundNote = c.HoundNote,
        CanRestartHound = c.CanRestartHoundCall,
        BusyChoices = c.ShowBusyChoices,
        WhenFreeSet = c.WhenFreeSet,
    };

    /// <summary>
    /// The contact map's two ends: my grid, and theirs from the exchange, the heard station or QRZ, in that order.
    /// Null when neither is known. No position is guessed from the call sign.
    /// </summary>
    internal static RemoteContactMap? ContactMap(ContactView c, SessionSnapshot s, DateTime nowUtc, RemoteContext ctx)
    {
        var station = s.Stations.FirstOrDefault(x => Callsign.EqualsCall(x.Call, c.DxCall));
        var q = ctx.QrzLookup(c.DxCall);
        var theirGrid = new[] { c.DxGrid, station?.Grid, q?.Grid }.FirstOrDefault(Grid.IsGrid4Or6) ?? string.Empty;
        var myGrid = Grid.IsGrid4Or6(s.MyGrid) ? s.MyGrid : string.Empty;
        var me = Grid.ToLatLon(myGrid);
        var them = Grid.ToLatLon(theirGrid);
        if (me is null && them is null) return null;

        string distance = string.Empty, shortPath = string.Empty, longPath = string.Empty;
        if (me is { } a && them is { } b)
        {
            distance = StationText.Distance(GreatCircle.DistanceKm(a, b), ctx.Units);
            var bearing = GreatCircle.BearingDegrees(a, b);
            shortPath = bearing.ToString(CultureInfo.InvariantCulture) + "°";
            longPath = ((bearing + 180) % 360).ToString(CultureInfo.InvariantCulture) + "°";
        }
        var offset = q is null ? null : StationClock.Offset(q.GmtOffset, q.ObservesDst, station?.EntityKey, station?.Continent, nowUtc);
        var sun = SolarPosition.Subsolar(nowUtc);
        return new RemoteContactMap(Point(me), Point(them), myGrid.ToUpperInvariant(), theirGrid.ToUpperInvariant(), distance, shortPath, longPath,
                                    StationClock.Describe(offset, nowUtc) ?? string.Empty,
                                    // Whole degrees (four minutes of time), so the phone redraws the map only when the shading moves.
                                    [Math.Round(sun.Lat), Math.Round(sun.Lon)]);

        static double[]? Point(LatLon? p) => p is { } v ? [Round(v.Lat), Round(v.Lon)] : null;
        static double Round(double x) => Math.Round(x, 2);
    }

    private static string Look(StepLook look) => look switch
    {
        StepLook.Done => "done",
        StepLook.Transmitting => "sending",
        StepLook.Waiting => "waiting",
        _ => "upcoming",
    };

    // Same wording as the Calling you bar on the Operate view.
    private static RemoteCaller Caller(WaitingCaller w, SessionSnapshot s, bool inContact)
    {
        var st = s.Stations.FirstOrDefault(x => Callsign.EqualsCall(x.Call, w.Call));
        var need = s.Rank.CallingMe.FirstOrDefault(x => Callsign.EqualsCall(x.Station.Call, w.Call))?.Need.Tag;
        var verb = w.AfterStop ? "Resume" : "Answer";
        var line = w.AfterStop
            ? $"Last heard at {w.LastCalledUtc.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} · {Report.Format(w.Snr)}"
            : $"Called you at {w.FirstCalledUtc.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} · {Report.Format(w.Snr)}";
        var button = inContact ? (w.AnswerAfter ? $"Will {verb.ToLowerInvariant()} after this contact" : $"{verb} after this contact") : verb;
        return new RemoteCaller(w.Call, st is null ? string.Empty : StationText.Place(st.Entity, st.Region, st.City), need is { } n ? StationText.Need(n, s.Band) : string.Empty,
            line, button, inContact ? "answerAfter" : "answer", w.AnswerAfter, w.AfterStop ? $"Replied after you stopped: {w.LastMessage}" : string.Empty);
    }
}
