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

/// <summary>Queue on the phone page: during a contact a row has Queue beside Call; Call still calls at once.</summary>
public sealed class RemotePageCallNextTests
{
    // Stubs for what rowCallButton and queueButton use from the page: el, button, cmd and state.
    private const string Stubs = """
        const sent = [];
        const state = { radioOk: true };
        function cmd(type, args) { sent.push(type + " " + JSON.stringify(args)); }
        function el(tag, cls, text) { return { tag, className: cls || "", textContent: text || "", attrs: {}, setAttribute(k, v) { this.attrs[k] = v; } }; }
        function button(text, cls, onClick, disabled) { const b = el("button", cls, text); b.onclick = onClick; b.disabled = !!disabled; return b; }
        """;

    private static string Click(string function, string row, bool radioOk = true) =>
        RemotePageScript.Run(function, Stubs + $$"""
            state.radioOk = {{(radioOk ? "true" : "false")}};
            const b = {{function}}({{row}}, "");
            if (!b) { console.log("none"); } else {
              b.onclick();
              console.log([b.textContent, b.className, b.disabled, sent.join(";")].join("|"));
            }
            """);

    [Fact]
    public void RowCallButton_NotInContact_Calls()
    {
        Click("rowCallButton", "{ call: 'JA1AAA', button: 'Call', next: '' }").Should().Be("Call||false|call {\"call\":\"JA1AAA\"}");
    }

    [Fact]
    public void RowCallButton_InContact_StillCallsAtOnce()
    {
        Click("rowCallButton", "{ call: 'JA1AAA', button: 'Call', next: 'next' }").Should().Be("Call||false|call {\"call\":\"JA1AAA\"}");
    }

    [Fact]
    public void RowCallButton_NoButton_None()
    {
        Click("rowCallButton", "{ call: 'JA1AAA', button: '', next: 'next' }").Should().Be("none");
    }

    [Fact]
    public void QueueButton_NotInContact_None()
    {
        Click("queueButton", "{ call: 'JA1AAA', button: 'Call', next: '' }").Should().Be("none");
    }

    [Fact]
    public void QueueButton_InContact_Queues()
    {
        Click("queueButton", "{ call: 'JA1AAA', button: 'Call', next: 'next' }").Should().Be("Queue||false|callNext {\"call\":\"JA1AAA\",\"on\":true}");
    }

    [Fact]
    public void QueueButton_BusyRepeatWithNoCallButton_StillQueues()
    {
        Click("queueButton", "{ call: 'JA1AAA', button: '', next: 'next' }").Should().StartWith("Queue||false|callNext");
    }

    [Fact]
    public void QueueButton_Queued_TakesOffAndIsMarked()
    {
        Click("queueButton", "{ call: 'JA1AAA', button: 'Call', next: 'queued' }").Should().Be("Queued|marked|false|callNext {\"call\":\"JA1AAA\",\"on\":false}");
    }

    [Fact]
    public void QueueButton_QueuedWithRadioDown_StillCancellable()
    {
        Click("queueButton", "{ call: 'JA1AAA', button: 'Call', next: 'queued' }", radioOk: false).Should().Contain("|false|", "taking a station off the queue never transmits");
    }

    [Fact]
    public void QueueButton_RadioDown_Disabled()
    {
        Click("queueButton", "{ call: 'JA1AAA', button: 'Call', next: 'next' }", radioOk: false).Should().Contain("|true|");
    }
}
