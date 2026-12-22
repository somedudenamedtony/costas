// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using FluentAssertions;
using Xunit;

namespace Ft8Client.App.Tests;

/// <summary>
/// Roadmap #284: HALT TX on the phone page is never shown as idle while something would still go on air without
/// another tap. Runs the page's own <c>haltState</c> under node.
/// </summary>
public sealed class RemotePageHaltTests
{
    private static string Halt(string state) =>
        RemotePageScript.Run("haltState", $"const h = haltState({state}); console.log((h.busy ? 'busy' : 'idle') + '|' + h.text);");

    [Theory]
    [InlineData("{ transmitting: true }")]
    [InlineData("{ callingCq: true }")]
    [InlineData("{ contact: { active: true } }")]
    [InlineData("{ transmitting: true, autoCall: true, callWhenFreeArmed: true }")]
    public void HaltState_OnAir_BusyAndStopsTransmitting(string state)
    {
        Halt(state).Should().Be("busy|Stops transmitting now. Receive keeps running.");
    }

    [Fact]
    public void HaltState_AutoCallBetweenContacts_BusyAndSaysItStopsAutoCall()
    {
        Halt("{ autoCall: true, contact: { active: false } }").Should().Be("busy|Stops Auto-call before its next call. Receive keeps running.");
    }

    [Fact]
    public void HaltState_StationMarkedCallWhenFree_BusyAndSaysItStopsIt()
    {
        Halt("{ callWhenFreeArmed: true, contact: null }").Should().Be("busy|Stops Call when free before it calls. Receive keeps running.");
    }

    [Fact]
    public void HaltState_AutoCallAndCallWhenFree_NamesBoth()
    {
        Halt("{ autoCall: true, callWhenFreeArmed: true }").Should().Be("busy|Stops Auto-call and Call when free before they call. Receive keeps running.");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{ contact: null, autoCall: false, callWhenFreeArmed: false }")]
    [InlineData("{ contact: { active: false } }")]
    public void HaltState_NothingPending_Idle(string state)
    {
        Halt(state).Should().Be("idle|Radio is receiving only");
    }
}
