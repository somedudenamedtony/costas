// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using FluentAssertions;
using Ft8Client.App.Services;

namespace Ft8Client.App.Tests;

/// <summary>Telling at start-up whether the last run closed properly (<see cref="RunMarker"/>).</summary>
public sealed class RunMarkerTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 12, 25, 5, 0, 0, DateTimeKind.Utc);
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("costas-runmarker");

    private string MarkerPath => Path.Combine(_dir.FullName, RunMarker.FileName);

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void Start_NoMarker_LastRunCleanAndMarkerWritten()
    {
        var marker = RunMarker.Start(_dir.FullName, T0);

        marker.LastRunEndedBadly.Should().BeFalse();
        File.Exists(MarkerPath).Should().BeTrue("a reset during this run must be noticed next time");
        File.ReadAllText(MarkerPath).Should().StartWith("2026-12-25T05:00:00");
    }

    [Fact]
    public void Start_MarkerLeftByLastRun_LastRunEndedBadly()
    {
        File.WriteAllText(MarkerPath, "2026-12-24T05:00:00.0000000Z 123\n");

        RunMarker.Start(_dir.FullName, T0).LastRunEndedBadly.Should().BeTrue();
        File.ReadAllText(MarkerPath).Should().StartWith("2026-12-25T05:00:00", "this run's marker replaces the old one");
    }

    [Fact]
    public void End_ClosedProperly_NextStartIsClean()
    {
        RunMarker.Start(_dir.FullName, T0).End();

        File.Exists(MarkerPath).Should().BeFalse();
        RunMarker.Start(_dir.FullName, T0.AddMinutes(1)).LastRunEndedBadly.Should().BeFalse();
    }

    [Fact]
    public void End_CalledTwice_SecondDoesNothing()
    {
        var marker = RunMarker.Start(_dir.FullName, T0);
        marker.End();
        // Another run's marker written since must survive this run's second End.
        File.WriteAllText(MarkerPath, "other\n");

        marker.End();

        File.Exists(MarkerPath).Should().BeTrue();
    }

    [Fact]
    public void End_MarkerAlreadyGone_DoesNotThrow()
    {
        var marker = RunMarker.Start(_dir.FullName, T0);
        File.Delete(MarkerPath);

        marker.Invoking(m => m.End()).Should().NotThrow();
    }

    [Fact]
    public void Start_FolderMissing_CountsAsCleanAndDoesNotThrow()
    {
        var missing = Path.Combine(_dir.FullName, "gone");

        var marker = RunMarker.Start(missing, T0);

        marker.LastRunEndedBadly.Should().BeFalse("the marker only decides whether to offer help; it must never stop Costas starting");
        marker.Invoking(m => m.End()).Should().NotThrow();
    }

    [Fact]
    public void Start_MarkerPathIsAFolder_CountsAsCleanAndDoesNotThrow()
    {
        Directory.CreateDirectory(MarkerPath);

        var marker = RunMarker.Start(_dir.FullName, T0);

        marker.LastRunEndedBadly.Should().BeFalse();
        marker.Invoking(m => m.End()).Should().NotThrow();
        Directory.Exists(MarkerPath).Should().BeTrue("a folder is never deleted in its place");
    }
}
