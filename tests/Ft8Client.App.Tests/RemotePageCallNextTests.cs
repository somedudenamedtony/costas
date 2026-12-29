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

    // pinnedRow with the page's real queueButton and stand-ins for the other buttons: prints the row's buttons in order.
    private static string PinnedButtons(string row)
    {
        var queue = RemotePageScript.FunctionRegex("queueButton").Match(RemotePageScript.Page()).Value;
        return RemotePageScript.Run("pinnedRow", Stubs + queue + $$"""

            // Replaces the stub el (a later declaration wins): pinnedRow appends to its elements.
            function el(tag, cls, text) {
              return { tag, className: cls || "", textContent: text || "", attrs: {}, children: [], setAttribute(k, v) { this.attrs[k] = v; },
                append(...xs) { this.children.push(...xs); } };
            }
            const elx = el;
            function pinButton(call) { return elx("button", "pin", "pin"); }
            function callButton(call, text) { return text ? elx("button", "", text) : null; }
            function freeButton(call, marked) { return elx("button", "", marked ? "Cancel" : "Call when free"); }
            function acts(...items) { const a = elx("span", "acts2"); a.append(...items.filter(Boolean)); return a; }
            function openDetails() {}
            const r = pinnedRow({{row}});
            const a = r.item.children.find(c => c.className === "acts2");
            const q = a.children.find(c => c.textContent.startsWith("Queue"));
            if (q) q.onclick();
            console.log(a.children.map(c => c.textContent).join(",") + "|" + sent.join(";"));
            """);
    }

    [Fact]
    public void PinnedRow_InContact_QueueBesideCall()
    {
        PinnedButtons("{ call: 'JA1AAA', need: '', calling: '', status: '', where: '', db: '', button: 'Call', canMarkFree: false, next: 'next' }")
            .Should().Be("pin,Call,Queue|callNext {\"call\":\"JA1AAA\",\"on\":true}");
    }

    [Fact]
    public void PinnedRow_Queued_QueuedTakesItOff()
    {
        PinnedButtons("{ call: 'JA1AAA', need: '', calling: '', status: '', where: '', db: '', button: 'Call', canMarkFree: false, next: 'queued' }")
            .Should().Be("pin,Call,Queued|callNext {\"call\":\"JA1AAA\",\"on\":false}");
    }

    [Fact]
    public void PinnedRow_NoContact_NoQueue()
    {
        PinnedButtons("{ call: 'JA1AAA', need: '', calling: '', status: '', where: '', db: '', button: 'Call', canMarkFree: false, next: '' }")
            .Should().Be("pin,Call|");
    }
}
