// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using FluentAssertions;
using Ft8Client.Audio.Backends;
using Xunit;

namespace Ft8Client.Audio.Tests;

public class PortAudioMacTests
{
    [Theory]
    [InlineData("USB Audio CODEC", "Core Audio", "USB Audio CODEC")]
    [InlineData("pulse", "ALSA", "pulse")]
    [InlineData("USB Audio CODEC", "JACK Audio Connection Kit", "USB Audio CODEC (JACK Audio Connection Kit)")]
    public void ShownName_UsualHostApi_ShowsTheDeviceNameAlone(string name, string host, string expected)
    {
        PortAudioDeviceName.Shown(name, host).Should().Be(expected);
    }

    [Fact]
    public void MacCandidates_AppBundle_LooksBesideTheAppThenInFrameworksThenTheRepository()
    {
        var root = Path.Combine(Path.GetTempPath(), "costas-pa-" + Guid.NewGuid().ToString("N"));
        var macOs = Path.Combine(root, "Costas.app", "Contents", "MacOS");

        var list = PortAudioLibrary.MacCandidates(macOs).ToList();

        list[0].Should().Be(Path.Combine(macOs, "libportaudio.2.dylib"));
        list[1].Should().Be(Path.Combine(root, "Costas.app", "Contents", "Frameworks", "libportaudio.2.dylib"));
        list.Should().Contain(Path.Combine(root, "third_party", "portaudio", "lib", "libportaudio.2.dylib"),
            "a development build runs from bin/Release below the repository");
        list.Should().EndWith(["/opt/homebrew/lib/libportaudio.2.dylib", "/usr/local/lib/libportaudio.2.dylib"]);
    }

    [Fact]
    public void TryCreate_OnMac_StartsPortAudioWithTheBuiltLibrary()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Core Audio is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;

        var backend = PortAudioBackend.TryCreate(out var why);

        backend.Should().NotBeNull(why);
        var all = backend!.ListInputs().Concat(backend.ListOutputs()).ToList();
        all.Should().OnlyContain(d => d.Id.StartsWith("Core Audio:", StringComparison.Ordinal) && !d.Name.EndsWith("(Core Audio)", StringComparison.Ordinal));
    }

    [Fact]
    public void Status_OnMac_ReadsAnAnswer()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The microphone permission is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;

        MacMicrophone.Status().Should().NotBe(MicrophoneAccess.Unknown, "AVFoundation answers on every Mac");
    }
}
