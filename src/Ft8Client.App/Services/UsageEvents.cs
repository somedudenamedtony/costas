// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using System.Globalization;
using Ft8Client.Data.Settings;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Keyboard;
using Ft8Client.Core.Logbook;
using Ft8Client.App.Engine;

namespace Ft8Client.App.Services;

/// <summary>
/// The properties sent with usage events. Only choices and counts: never a callsign, grid, name, frequency, port,
/// address or anything from the log.
/// </summary>
public static class UsageEvents
{
    /// <summary>"app_started": how the station is set up and which optional features are on.</summary>
    public static Dictionary<string, object> Started(AppSettings s, bool decoderFound, StartFacts? facts = null)
    {
        var rig = s.Profile.Rig;
        var p = new Dictionary<string, object>
        {
            ["telemetry_schema"] = 2,
            ["rig"] = rig.Mode,
            ["ptt"] = rig.Mode == RigModes.Hamlib ? rig.Ptt : "none",
            ["decoder"] = decoderFound ? "found" : "missing",
            ["setup_complete"] = OnOff(s.SetupComplete),
            ["mode"] = s.Operating.Mode,
            ["band"] = s.Operating.Band,
            ["theme"] = s.Appearance.Theme,
            ["units"] = s.Appearance.Units,
            ["qrz_logbook"] = OnOff(s.Qrz.LogbookEnabled),
            ["lotw"] = OnOff(s.Profile.Lotw.Enabled),
            ["eqsl"] = OnOff(s.Profile.Eqsl.UploadOnComplete || s.Profile.Eqsl.SyncEnabled),
            ["psk_feed"] = OnOff(s.PskReporter.FeedEnabled),
            ["psk_upload"] = OnOff(s.PskReporter.UploadSpots),
            ["rbn"] = OnOff(s.ReverseBeacon.Enabled),
            ["pota"] = OnOff(s.Pota.SpotsEnabled),
            ["dx_cluster"] = OnOff(s.DxCluster.Enabled),
            ["udp"] = OnOff(s.Udp.Enabled),
            ["remote"] = OnOff(s.Remote.Enabled),
            ["hunt_entries"] = s.Hunt.Targets.Count,
            ["auto_update"] = OnOff(s.Updates.CheckEnabled),
            ["layout"] = s.Appearance.Layout,
            ["profiles"] = s.Profiles.Count,
            ["remote_sign_in"] = OnOff(s.Remote.Enabled && s.Remote.RequireSignIn),
        };
        if (facts is not null)
        {
            p["install"] = facts.Install;
            p["channel"] = facts.Channel;
            p["install_age"] = UsageHistory.AgeBucket(facts.AgeDays);
            p["active_days_30"] = facts.ActiveDays30;
            p["features_tried"] = facts.FeaturesTried;
        }
        // The Hamlib model number says which radios Costas is used with; it is the same for every owner of that model.
        if (rig.Mode == RigModes.Hamlib && rig.Model is { } model) p["rig_model"] = model.ToString(CultureInfo.InvariantCulture);
        return p;
    }

    /// <summary>How long after the statistics start <see cref="SettledReadiness"/> is reported: start-up is over by then.</summary>
    public static readonly TimeSpan ReadinessSettleTime = TimeSpan.FromSeconds(90);

    /// <summary>True when the settled readiness is still to be sent this run and start-up is over.</summary>
    public static bool SettledReadinessDue(bool alreadySent, DateTime nowUtc, DateTime statisticsStartedUtc) =>
        !alreadySent && nowUtc - statisticsStartedUtc >= ReadinessSettleTime;

    /// <summary>
    /// "station_readiness_settled": which parts of the station work once start-up is over, the kind of radio set up, and
    /// whether a full FT8/FT4 slot has been received (an empty slot counts: it says audio and the decoder ran, not that
    /// anyone was on the air). Component availability only, not proof that transmitting works.
    /// </summary>
    public static Dictionary<string, object> SettledReadiness(string rigMode, bool radio, bool input, bool output, bool decoder, bool fullSlot) => new()
    {
        ["rig"] = rigMode,
        ["radio"] = radio ? "ready" : "not_ready",
        ["input"] = input ? "ready" : "not_ready",
        ["output"] = output ? "ready" : "not_ready",
        ["jt9"] = decoder ? "found" : "missing",
        ["received"] = fullSlot ? "yes" : "no",
    };

    /// <summary>A band and mode, such as 20m and FT8.</summary>
    public static Dictionary<string, object> BandMode(string band, string mode) => new()
    {
        ["band"] = band,
        ["mode"] = mode,
    };

    /// <summary>
    /// A band change and where it came from (<paramref name="via"/>): <c>menu</c>, <c>mode</c> (the mode list moved the
    /// band), <c>radio</c> (the operator turned the radio's own dial), <c>remote</c>, <c>cluster</c>, <c>hunt</c>,
    /// <c>wspr</c> (leaving WSPR) or <c>wspr_hop</c> (the beacon's band hopping). Lets a band insight be tied to the
    /// change it led to, without saying which station or frequency.
    /// </summary>
    public static Dictionary<string, object> BandChanged(string band, string mode, string via)
    {
        var p = BandMode(band, mode);
        p["via"] = via;
        return p;
    }

    /// <summary>How long a run lasted, as a range such as "30-60m".</summary>
    public static string RunLength(TimeSpan t) => t.TotalMinutes switch
    {
        < 5 => "<5m",
        < 30 => "5-30m",
        < 60 => "30-60m",
        < 120 => "1-2h",
        < 240 => "2-4h",
        < 480 => "4-8h",
        < 1440 => "8-24h",
        _ => "24h+",
    };

    /// <summary>A count capped at <paramref name="max"/>, so a rare large number cannot single out a station.</summary>
    public static int Capped(int n, int max = 100) => Math.Clamp(n, 0, max);

    /// <summary>
    /// The kind of device a remote page runs on, from its browser's User-Agent: phone, tablet or computer (an iPad that
    /// asks for desktop pages reads as a computer). Only the kind is kept, never the string.
    /// </summary>
    public static string DeviceKind(string? userAgent)
    {
        var ua = userAgent ?? string.Empty;
        bool Has(string s) => ua.Contains(s, StringComparison.OrdinalIgnoreCase);
        if (Has("iPad") || Has("Tablet") || (Has("Android") && !Has("Mobile"))) return "tablet";
        if (Has("iPhone") || Has("Mobile") || Has("Android")) return "phone";
        return "computer";
    }

    /// <summary>Normalize ADIF parent modes to the actual operating mode (FT4, PSK31, PSK63).</summary>
    public static string LoggedMode(string mode, string? submode = null) =>
        ModeInfo.TryParse(submode, out var sub) ? ModeInfo.Name(sub) :
        ModeInfo.TryParse(mode, out var main) ? ModeInfo.Name(main) : "other";

    /// <summary>Only supported mode and band categories reach the new outcome statistics.</summary>
    public static string SafeBand(string band) => band is
        "2190m" or "630m" or "560m" or "160m" or "80m" or "60m" or "40m" or "30m" or "20m" or "17m" or
        "15m" or "12m" or "10m" or "8m" or "6m" or "5m" or "4m" or "2m" or "1.25m" or "70cm" or "33cm" or "23cm"
        ? band : "other";

    /// <summary>Only a workflow, mode and band, never the target station or its messages.</summary>
    public static Dictionary<string, object> AttemptStarted(string band, Mode mode, ContactAttemptSource source) => new()
    {
        ["band"] = SafeBand(band),
        ["mode"] = ModeInfo.Name(mode),
        ["source"] = source.ToString().ToLowerInvariant(),
    };

    /// <summary>How a PSK or RTTY contact ended: workflow and outcome only, never the station, its text or the frequency.</summary>
    public static Dictionary<string, object> KeyboardContactEnded(string band, Mode mode, KeyboardContactEnd end) => new()
    {
        ["band"] = SafeBand(band),
        ["mode"] = ModeInfo.Name(mode),
        ["flow"] = end.TailEnder ? "tail_ender" : end.Flow == ContactFlow.AnswerCq ? "answer_cq" : "called_cq",
        ["outcome"] = end.Replaced ? "replaced" : end.Outcome switch
        {
            ContactOutcome.Logged => "logged",
            ContactOutcome.Watchdog => "watchdog",
            _ => "abandoned",
        },
        ["sent"] = end.Sent,
    };

    /// <summary>Terminal exchange outcome; "logged" means the engine requested a log write, not database persistence.</summary>
    public static Dictionary<string, object> AttemptEnded(ContactAttemptTelemetry attempt)
    {
        var p = AttemptStarted(attempt.Band, attempt.Mode, attempt.Result.Source);
        var r = attempt.Result;
        p["outcome"] = r.Logged ? "log_requested" :
            r.Interruption == ContactAttemptInterruption.GuardRefused ? "guard_refused" :
            r.Interruption == ContactAttemptInterruption.TxFault ? "tx_fault" :
            r.Interruption == ContactAttemptInterruption.Replaced ? "replaced" : r.Outcome switch
        {
            ContactOutcome.Logged => "complete_unlogged",
            ContactOutcome.NoReply => "no_reply",
            ContactOutcome.AnsweredOther => "answered_other",
            ContactOutcome.Watchdog => "watchdog",
            ContactOutcome.Abandoned => "abandoned",
            _ => "other",
        };
        p["sent"] = r.Transmitted ? "yes" : "no";
        p["duration"] = r.Elapsed.TotalMinutes switch { < 1 => "<1m", < 3 => "1-3m", _ => "3m+" };
        return p;
    }

    /// <summary>Coarse, bounded ranking context; not receiver names, grades, reports or an exact rank.</summary>
    public static Dictionary<string, object> Recommendation(ContactAttemptTelemetry attempt) => new()
    {
        ["mode"] = ModeInfo.Name(attempt.Mode),
        ["source"] = attempt.Result.Source.ToString().ToLowerInvariant(),
        ["rank"] = attempt.Rank is "first" or "2-5" or "6+" ? attempt.Rank : "unknown",
        ["hears"] = attempt.Hears?.ToString().ToLowerInvariant() ?? "unknown",
        ["need"] = attempt.Need switch { null => "unknown", NeedTag.Worked => "worked", _ => "needed" },
        ["log_requested"] = attempt.Result.Logged ? "yes" : "no",
    };

    /// <summary>Duration bucket for short operation and setup measurements.</summary>
    public static string ShortDuration(TimeSpan elapsed) => elapsed.TotalSeconds switch
    {
        < 5 => "<5s",
        < 30 => "5-30s",
        < 60 => "30-60s",
        < 180 => "1-3m",
        < 600 => "3-10m",
        _ => "10m+",
    };

    /// <summary>Number of records in a transferred ADIF file, in coarse buckets rather than exact log sizes.</summary>
    public static string RecordCount(int n) => n switch
    {
        <= 0 => "0",
        <= 10 => "1-10",
        <= 100 => "11-100",
        <= 1000 => "101-1000",
        <= 10000 => "1001-10000",
        _ => "10000+",
    };

    private static string OnOff(bool on) => on ? "on" : "off";
}
