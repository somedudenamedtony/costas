// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Ft8Client.App.Services;

namespace Ft8Client.App.Tests;

/// <summary>
/// A shutdown request that arrives while Costas is already closing (Sentry COSTAS-7: a Windows restart during the clean
/// stop threw "Application is already shutting down." from inside the window message and crashed Costas).
/// </summary>
public sealed class ShutdownReentryGuardTests
{
    [Fact]
    public void OnShutdownRequested_NotClosing_LeftAlone()
    {
        var guard = new ShutdownReentryGuard();
        var e = new ShutdownRequestedEventArgs();

        guard.OnShutdownRequested(e);

        e.Cancel.Should().BeFalse("the first request is the one that closes Costas");
        guard.Exiting.Should().BeFalse();
    }

    [Fact]
    public void OnShutdownRequested_AlreadyClosing_Cancelled()
    {
        var guard = new ShutdownReentryGuard();
        guard.MarkExiting();
        var e = new ShutdownRequestedEventArgs();

        guard.OnShutdownRequested(e);

        e.Cancel.Should().BeTrue("Avalonia throws for a second shutdown that is not cancelled");
    }

    [Fact]
    public void Attach_RequestDuringExit_CancelledButEarlierRequestNot()
    {
        var desktop = FakeLifetime.Create(out var events);
        new ShutdownReentryGuard().Attach(desktop);
        var before = new ShutdownRequestedEventArgs();
        var during = new ShutdownRequestedEventArgs();

        events.RaiseShutdownRequested(desktop, before);
        events.RaiseExit(desktop);
        events.RaiseShutdownRequested(desktop, during);

        before.Cancel.Should().BeFalse();
        during.Cancel.Should().BeTrue();
    }

    [Fact]
    public void Attach_ExitHandlerAskedToShutDownAgain_TheRequestIsCancelled()
    {
        // The handler subscribed after the guard is Costas's own clean stop; a request it lets in is cancelled.
        var desktop = FakeLifetime.Create(out var events);
        new ShutdownReentryGuard().Attach(desktop);
        ShutdownRequestedEventArgs? nested = null;
        desktop.Exit += (_, _) =>
        {
            nested = new ShutdownRequestedEventArgs();
            events.RaiseShutdownRequested(desktop, nested);
        };

        events.RaiseExit(desktop);

        nested!.Cancel.Should().BeTrue();
    }

    // A lifetime whose Exit and ShutdownRequested the test raises; nothing else is used.
    public class FakeLifetime : DispatchProxy
    {
        private Events _events = new();

        public static IClassicDesktopStyleApplicationLifetime Create(out Events events)
        {
            var proxy = DispatchProxy.Create<IClassicDesktopStyleApplicationLifetime, FakeLifetime>();
            events = ((FakeLifetime)(object)proxy)._events;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method?.Name)
            {
                case "add_Exit":
                    _events.Exit.Add((EventHandler<ControlledApplicationLifetimeExitEventArgs>)args![0]!);
                    return null;
                case "add_ShutdownRequested":
                    _events.Shutdown.Add((EventHandler<ShutdownRequestedEventArgs>)args![0]!);
                    return null;
                default:
                    throw new NotSupportedException(method?.Name);
            }
        }
    }

    public sealed class Events
    {
        public readonly List<EventHandler<ControlledApplicationLifetimeExitEventArgs>> Exit = [];
        public readonly List<EventHandler<ShutdownRequestedEventArgs>> Shutdown = [];

        public void RaiseExit(object sender)
        {
            foreach (var h in Exit.ToList()) h(sender, new ControlledApplicationLifetimeExitEventArgs(0));
        }

        public void RaiseShutdownRequested(object sender, ShutdownRequestedEventArgs e)
        {
            foreach (var h in Shutdown.ToList()) h(sender, e);
        }
    }
}
