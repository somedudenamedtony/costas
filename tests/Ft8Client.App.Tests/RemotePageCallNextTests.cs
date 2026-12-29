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

/// <summary>Call next on the phone page: a row's Call button queues during a contact, and a queued one takes it off.</summary>
public sealed class RemotePageCallNextTests
{
    // Stubs for what rowCallButton uses from the page: el, button, cmd and state.
    private const string Stubs = """
        const sent = [];
        const state = { radioOk: true };
        function cmd(type, args) { sent.push(type + " " + JSON.stringify(args)); }
        function el(tag, cls, text) { return { tag, className: cls || "", textContent: text || "", attrs: {}, setAttribute(k, v) { this.attrs[k] = v; } }; }
        function button(text, cls, onClick, disabled) { const b = el("button", cls, text); b.onclick = onClick; b.disabled = !!disabled; return b; }
        """;

    private static string Click(string row, bool radioOk = true) =>
        RemotePageScript.Run("rowCallButton", Stubs + $$"""
            state.radioOk = {{(radioOk ? "true" : "false")}};
            const b = rowCallButton({{row}}, "");
            if (!b) { console.log("none"); } else {
              b.onclick();
              console.log([b.textContent, b.className, b.disabled, sent.join(";")].join("|"));
            }
            """);

    [Fact]
    public void RowCallButton_NotInContact_Calls()
    {
        Click("{ call: 'JA1AAA', button: 'Call', next: '' }").Should().Be("Call||false|call {\"call\":\"JA1AAA\"}");
    }

    [Fact]
    public void RowCallButton_InContact_Queues()
    {
        Click("{ call: 'JA1AAA', button: 'Queue', next: 'next' }").Should().Be("Queue||false|callNext {\"call\":\"JA1AAA\",\"on\":true}");
    }

    [Fact]
    public void RowCallButton_Queued_TakesOffAndIsMarked()
    {
        Click("{ call: 'JA1AAA', button: 'Queued', next: 'queued' }").Should().Be("Queued|marked|false|callNext {\"call\":\"JA1AAA\",\"on\":false}");
    }

    [Fact]
    public void RowCallButton_QueuedWithRadioDown_StillCancellable()
    {
        Click("{ call: 'JA1AAA', button: 'Queued', next: 'queued' }", radioOk: false).Should().Contain("|false|", "taking a station off the queue never transmits");
    }

    [Fact]
    public void RowCallButton_RadioDown_CallDisabled()
    {
        Click("{ call: 'JA1AAA', button: 'Queue', next: 'next' }", radioOk: false).Should().Contain("|true|");
    }

    [Fact]
    public void RowCallButton_NoButton_None()
    {
        Click("{ call: 'JA1AAA', button: '', next: '' }").Should().Be("none");
    }
}
