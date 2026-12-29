// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.Tests;

/// <summary>
/// The phone's contact buttons when a call stopped because the station was busy: Call anyway and Call when free, as on
/// the desk (owner request 2026-12-29).
/// </summary>
public class RemotePageBusyChoicesTests
{
    private static string Buttons(string contact) =>
        RemotePageScript.Run("contactButtons",
            $"const s = {{ contact: {contact}, radioOk: true, callingCq: false, macros: [], canAutoCall: false, autoCall: false }};" +
            "console.log(contactButtons(s).map(b => b[0] + ':' + b[2] + (b[5] && b[5].call ? '=' + b[5].call : '')).join('|'));");

    [Fact]
    public void ContactButtons_StoppedBecauseBusy_CallAnywayAndCallWhenFreeBeforeCallCq() =>
        Buttons("{ active: false, steps: [{}], call: 'N8WCR', busyChoices: true, whenFreeSet: false }")
            .Should().Be("Call anyway:callAnyway=N8WCR|Call when free:callWhenFreePin=N8WCR|Call CQ:cq");

    [Fact]
    public void ContactButtons_BusyAndAlreadyMarked_OnlyCallAnyway() =>
        Buttons("{ active: false, steps: [{}], call: 'N8WCR', busyChoices: true, whenFreeSet: true }")
            .Should().Be("Call anyway:callAnyway=N8WCR|Call CQ:cq");

    [Fact]
    public void ContactButtons_OtherEndedContact_NoBusyButtons() =>
        Buttons("{ active: false, steps: [{}], call: 'N8WCR', busyChoices: false, whenFreeSet: false }")
            .Should().Be("Call CQ:cq");

    [Fact]
    public void ContactButtons_NoContact_NoBusyButtons() =>
        Buttons("null").Should().Be("Call CQ:cq");
}
