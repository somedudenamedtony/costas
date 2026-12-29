// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Avalonia;
using Avalonia.Rendering.Composition;
using Ft8Client.App.Engine;
using Ft8Client.App.Services;
using Serilog;
using Velopack;

namespace Ft8Client.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // First, before anything else: Velopack's installer and updater start the app with their own arguments to run
        // install and update steps, and this handles those and exits. Otherwise it returns at once.
        VelopackApp.Build().Run();
        // After an update: the splash that covered it says Costas is opening (it closes when the window is up).
        UpdateSplashLauncher.SignalStarted();
        var cmd = CommandLine.Parse(args);
        s_mainThread = Environment.CurrentManagedThreadId;
        // An exception on any other thread (capture, decoding, a timer) ends the process without passing the catch
        // below, and a radio keyed over CAT would stay keyed with nobody left to unkey it.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LastChance(e.ExceptionObject as Exception);
        try
        {
            App.Host = AppHost.StartAsync(cmd).GetAwaiter().GetResult();
            var cpu = DrawingChoice.UseCpu(cmd, App.Host.Settings.Current.Appearance, OperatingSystem.IsLinux());
            if (cpu) Log.Information("Drawing the windows with the CPU, not the graphics card");
            DrawingChoice.CpuInUse = cpu;
            var code = BuildAvaloniaApp(cpu).StartWithClassicDesktopLifetime(args);
            // The app has shut down (radio, jt9 and log closed), so an update that installs elsewhere can start Costas again.
            if (UpdateService.RunAfterExit is { } next) System.Diagnostics.Process.Start(next)?.Dispose();
            return code;
        }
        catch (AlreadyRunningException)
        {
            // The running copy has been asked to come to the front; nothing was opened here.
            return 0;
        }
        catch (RadioNameException ex)
        {
            // A hand-made shortcut with a name that cannot be a folder: nothing was opened, and it is not a crash.
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Unhandled exception");
            Ft8Client.Integrations.Crash.CrashReporter.Capture(ex);
            App.Host?.RunMarker?.End();
            ReleasePtt();
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            // Sends a crash report that is waiting (briefly, and only when online); the cache keeps it otherwise.
            App.Host?.Crashes?.Dispose();
            Log.CloseAndFlush();
        }
    }

    private static int s_lastChance;

    // The transmitter the crash path unkeys: the running app's. A test points it at its own.
    internal static Func<Transmitter?> CrashTransmitter { get; set; } = () => App.Host?.Transmitter;

    // Main's thread, which Avalonia's dispatcher runs on.
    private static int s_mainThread;

    // The process is about to end: get the error reported, release PTT while rigctld is still there to do it (it ends
    // with Costas), and send the report. Often called on the UI thread, from inside a window message.
    internal static void LastChance(Exception? ex)
    {
        if (Interlocked.Exchange(ref s_lastChance, 1) != 0) return;
        try
        {
            Log.Fatal(ex, "Unhandled exception on {Thread}",
                Environment.CurrentManagedThreadId == s_mainThread ? "the UI thread" : "a background thread");
            // Queued at once, so a release that runs out of time cannot cost the report.
            if (ex is not null) Ft8Client.Integrations.Crash.CrashReporter.Capture(ex);
            // A crash is reported on its own; it must not read as a frozen screen at the next start.
            App.Host?.RunMarker?.End();
            ReleasePtt();
            // The process ends right after this handler: send the report now (only when online; the cache keeps it otherwise).
            Ft8Client.Integrations.Crash.CrashReporter.Flush(TimeSpan.FromSeconds(3));
        }
        catch (Exception lastEx)
        {
            Log.Error(lastEx, "Handling the unhandled exception failed");
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    // Releases PTT on the way out of a crash, within ExitPttRelease.Deadline, and logs what happened.
    private static void ReleasePtt()
    {
        var tx = CrashTransmitter();
        var result = ExitPttRelease.Run(tx is null ? null : tx.ReleaseForExitAsync, ExitPttRelease.Deadline);
        switch (result.Outcome)
        {
            case ExitPttReleaseOutcome.TimedOut:
                Log.Error("PTT release on exit did not finish in {Seconds} s; the radio may still be keyed", ExitPttRelease.Deadline.TotalSeconds);
                break;
            case ExitPttReleaseOutcome.Failed:
                Log.Error(result.Error, "PTT release on exit failed; the radio may still be keyed");
                break;
        }
    }

    /// <summary>Used by the designer and by Main.</summary>
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(drawWithCpu: false);

    /// <summary>The app, drawn with the CPU on Linux when <paramref name="drawWithCpu"/> (<see cref="DrawingChoice"/>).</summary>
    internal static AppBuilder BuildAvaloniaApp(bool drawWithCpu)
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
        if (Composition(OperatingSystem.IsLinux()) is { } composition) builder = builder.With(composition);
        return drawWithCpu ? builder.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] }) : builder;
    }

    /// <summary>
    /// Linux only: redraw each changed part of the window on its own (up to <see cref="MaxDirtyRects"/> of them) rather than
    /// one box around them all. The slot countdown near the top and the waterfall at the bottom change several times a
    /// second, and one box around both was nearly the whole window, so all of it was redrawn every time (issue #311: at
    /// 4K that took 42% of a CPU core, 35% with this). Windows keeps Avalonia's default, which has had no complaints.
    /// </summary>
    internal static CompositionOptions? Composition(bool linux) =>
        linux ? new CompositionOptions { UseRegionDirtyRectClipping = true, MaxDirtyRects = MaxDirtyRects } : null;

    /// <summary>The most separate parts redrawn on their own before Avalonia merges them (<see cref="Composition"/>).</summary>
    internal const int MaxDirtyRects = 8;
}
