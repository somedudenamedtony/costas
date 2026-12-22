// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using System.Text.Json;
using Ft8Client.App.Services;
using Ft8Client.App.Engine;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Keyboard;
using Ft8Client.Core.Ranking;
using Ft8Client.Data.Settings;

namespace Ft8Client.App.Tests;

public class UsageEventsTests
{
    [Fact]
    public void Started_StationWithCallGridAndPort_SendsNoneOfThem()
    {
        var s = new AppSettings();
        s.Profile.Callsign = "W7LIT";
        s.Profile.Grid = "DN40";
        s.Profile.Rig.Mode = RigModes.Hamlib;
        s.Profile.Rig.Model = 1049;
        s.Profile.Rig.Port = "COM3";

        var json = JsonSerializer.Serialize(UsageEvents.Started(s, decoderFound: true));

        json.Should().NotContain("W7LIT").And.NotContain("DN40").And.NotContain("COM3");
        json.Should().Contain("\"rig\":\"hamlib\"").And.Contain("\"rig_model\":\"1049\"");
    }
    [Fact]
    public void Started_WithFacts_SendsInstallAndAdoptionButNoStationDetails()
    {
        var s = new AppSettings();
        s.Profile.Callsign = "W7LIT";
        s.Profile.Grid = "DN40";
        var p = UsageEvents.Started(s, decoderFound: true, new StartFacts("velopack", "release", 12, 9, 7));

        p["install"].Should().Be("velopack");
        p["channel"].Should().Be("release");
        p["install_age"].Should().Be("8-30d");
        p["active_days_30"].Should().Be(9);
        p["features_tried"].Should().Be(7);
        JsonSerializer.Serialize(p).Should().NotContain("W7LIT").And.NotContain("DN40");
    }

    [Theory]
    [InlineData(2, "<5m")]
    [InlineData(45, "30-60m")]
    [InlineData(150, "2-4h")]
    [InlineData(2000, "24h+")]
    public void RunLength_Minutes_GivesRange(int minutes, string expected) =>
        UsageEvents.RunLength(TimeSpan.FromMinutes(minutes)).Should().Be(expected);

    [Theory]
    [InlineData("MFSK", "FT4", "FT4")]
    [InlineData("PSK", "PSK31", "PSK31")]
    [InlineData("PSK", "PSK63", "PSK63")]
    [InlineData("FT8", null, "FT8")]
    [InlineData("W7LIT", "DN40", "other")]
    public void LoggedMode_AdifModeAndSubmode_GivesOperatingMode(string mode, string? submode, string expected) =>
        UsageEvents.LoggedMode(mode, submode).Should().Be(expected);

    [Fact]
    public void AttemptEnded_OnlyBoundedCategoriesAndNoStationData()
    {
        var result = new ContactAttemptResult(ContactAttemptSource.Ranked, ContactFlow.AnswerCq,
            ContactOutcome.Abandoned, false, true, TimeSpan.FromSeconds(42), ContactAttemptInterruption.TxFault);
        var attempt = new ContactAttemptTelemetry("W7LIT", Mode.Ft4, result, "DN40", HearsYouKind.Direct);
        var p = UsageEvents.AttemptEnded(attempt);
        p["band"].Should().Be("other");
        p["mode"].Should().Be("FT4");
        p["outcome"].Should().Be("tx_fault");
        p.Keys.Should().BeEquivalentTo(new[] { "band", "mode", "source", "outcome", "sent", "duration" });
        var rank = UsageEvents.Recommendation(attempt);
        rank["rank"].Should().Be("unknown");
        rank["hears"].Should().Be("direct");
        JsonSerializer.Serialize(new[] { p, rank }).Should().NotContain("W7LIT").And.NotContain("DN40");
    }

    [Theory]
    [InlineData(ContactAttemptInterruption.Replaced, false, "replaced")]
    [InlineData(ContactAttemptInterruption.None, false, "abandoned")]
    [InlineData(ContactAttemptInterruption.Replaced, true, "log_requested")]
    public void AttemptEnded_ReplacedByANewCall_CountedApartFromAbandon(ContactAttemptInterruption interruption, bool logged, string expected)
    {
        // An attempt that had already asked for its log entry stays a success, whatever came after it.
        var result = new ContactAttemptResult(ContactAttemptSource.Ranked, ContactFlow.AnswerCq, ContactOutcome.Abandoned, logged, false,
            TimeSpan.FromSeconds(20), interruption);

        UsageEvents.AttemptEnded(new ContactAttemptTelemetry("20m", Mode.Ft8, result, "unknown", null))["outcome"].Should().Be(expected);
    }

    [Fact]
    public void Capped_LargeCount_IsCapped() => UsageEvents.Capped(250).Should().Be(100);

    [Theory]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) Mobile/15E148 Safari/604.1", "phone")]
    [InlineData("Mozilla/5.0 (Linux; Android 14; Pixel 8) Chrome/120 Mobile Safari/537.36", "phone")]
    [InlineData("Mozilla/5.0 (Linux; Android 13; SM-X700) Chrome/120 Safari/537.36", "tablet")]
    [InlineData("Mozilla/5.0 (iPad; CPU OS 16_0 like Mac OS X)", "tablet")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/120", "computer")]
    [InlineData(null, "computer")]
    public void DeviceKind_UserAgent_GivesKindOnly(string? ua, string expected) => UsageEvents.DeviceKind(ua).Should().Be(expected);

    [Theory]
    [InlineData(ContactFlow.AnswerCq, false, ContactOutcome.Logged, true, false, "answer_cq", "logged")]
    [InlineData(ContactFlow.CalledCq, false, ContactOutcome.Watchdog, true, false, "called_cq", "watchdog")]
    [InlineData(ContactFlow.CalledCq, true, ContactOutcome.Abandoned, false, false, "tail_ender", "abandoned")]
    [InlineData(ContactFlow.AnswerCq, false, ContactOutcome.Abandoned, true, true, "answer_cq", "replaced")]
    public void KeyboardContactEnded_EachEnding_CoarseFlowAndOutcomeOnly(ContactFlow flow, bool tailEnder, ContactOutcome outcome,
        bool sent, bool replaced, string expectedFlow, string expectedOutcome)
    {
        var p = UsageEvents.KeyboardContactEnded("20m", Mode.Rtty, new KeyboardContactEnd(flow, tailEnder, outcome, sent, replaced));

        p.Should().BeEquivalentTo(new Dictionary<string, object>
        {
            ["band"] = "20m", ["mode"] = ModeInfo.Name(Mode.Rtty), ["flow"] = expectedFlow, ["outcome"] = expectedOutcome, ["sent"] = sent,
        });
    }

    [Theory]
    [InlineData("menu")]
    [InlineData("radio")]
    [InlineData("remote")]
    [InlineData("hunt")]
    public void BandChanged_Via_BandModeAndWhereOnly(string via)
    {
        UsageEvents.BandChanged("20m", "FT8", via).Should().BeEquivalentTo(new Dictionary<string, object>
        {
            ["band"] = "20m", ["mode"] = "FT8", ["via"] = via,
        });
    }

    [Fact]
    public void SettledReadiness_StationParts_OnlyFixedCategories()
    {
        var p = UsageEvents.SettledReadiness("hamlib", radio: true, input: false, output: true, decoder: true, fullSlot: false);

        p.Should().BeEquivalentTo(new Dictionary<string, object>
        {
            ["rig"] = "hamlib", ["radio"] = "ready", ["input"] = "not_ready", ["output"] = "ready", ["jt9"] = "found", ["received"] = "no",
        });
    }

    [Fact]
    public void SettledReadiness_NothingWorking_SaysSo()
    {
        var p = UsageEvents.SettledReadiness("none", radio: false, input: false, output: false, decoder: false, fullSlot: false);

        p["radio"].Should().Be("not_ready");
        p["output"].Should().Be("not_ready");
        p["jt9"].Should().Be("missing");
        p["received"].Should().Be("no");
    }

    [Fact]
    public void SettledReadiness_SlotReceived_Yes()
    {
        UsageEvents.SettledReadiness("vox", true, true, true, true, fullSlot: true)["received"].Should().Be("yes");
    }

    [Theory]
    [InlineData(false, 89, false)]
    [InlineData(false, 90, true)]
    [InlineData(false, 3600, true)]
    [InlineData(true, 90, false)]
    [InlineData(true, 3600, false)]
    public void SettledReadinessDue_AfterStartUpOnceARun(bool sent, int secondsSinceStart, bool due)
    {
        var started = new DateTime(2026, 12, 22, 3, 0, 0, DateTimeKind.Utc);

        UsageEvents.SettledReadinessDue(sent, started.AddSeconds(secondsSinceStart), started).Should().Be(due);
    }
}
