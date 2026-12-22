// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;

namespace Ft8Client.App.Tests;

/// <summary>
/// The AppImage's own menu entry (~/.local/share/applications/costas.desktop), which takes the place of an old .deb's so
/// the menu opens the copy that updates. Written into a scratch folder, never the real one.
/// </summary>
public sealed class LinuxMenuEntryTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("costas-menu-").FullName;
    private readonly string _icon;

    public LinuxMenuEntryTests()
    {
        _icon = Path.Combine(_home, "source-icon.png");
        File.WriteAllBytes(_icon, [0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_home, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string EntryPath => Path.Combine(_home, "applications", "costas.desktop");
    private string IconPath => Path.Combine(_home, "icons", "hicolor", "256x256", "apps", "costas.png");

    [Fact]
    public void Ensure_NoEntry_WritesOneThatStartsTheAppImage()
    {
        var path = LinuxMenuEntry.Ensure("/home/ron/Applications/CostasApp.AppImage", _icon, _home);

        path.Should().Be(EntryPath);
        var text = File.ReadAllText(EntryPath);
        text.Should().StartWith("[Desktop Entry]\n");
        text.Should().Contain("\nExec=\"/home/ron/Applications/CostasApp.AppImage\"\n");
        text.Should().Contain("\nTryExec=/home/ron/Applications/CostasApp.AppImage\n");
        text.Should().Contain("\nName=Costas\n").And.Contain("\nIcon=costas\n").And.Contain("\nCategories=HamRadio;Network;\n");
        File.ReadAllBytes(IconPath).Should().Equal(File.ReadAllBytes(_icon));
    }

    [Fact]
    public void Ensure_AppImageMoved_PointsAtTheNewPlace()
    {
        LinuxMenuEntry.Ensure("/home/ron/Downloads/CostasApp.AppImage", _icon, _home);

        LinuxMenuEntry.Ensure("/home/ron/Applications/CostasApp.AppImage", _icon, _home).Should().Be(EntryPath);

        File.ReadAllText(EntryPath).Should().Contain("Exec=\"/home/ron/Applications/CostasApp.AppImage\"").And.NotContain("Downloads");
    }

    [Fact]
    public void Ensure_AlreadyRight_LeavesTheFileAsItIs()
    {
        LinuxMenuEntry.Ensure("/home/ron/CostasApp.AppImage", _icon, _home);
        var written = File.GetLastWriteTimeUtc(EntryPath);
        File.SetLastWriteTimeUtc(EntryPath, written.AddDays(-1));

        LinuxMenuEntry.Ensure("/home/ron/CostasApp.AppImage", _icon, _home).Should().Be(EntryPath);

        File.GetLastWriteTimeUtc(EntryPath).Should().Be(written.AddDays(-1), "an unchanged entry is not rewritten at every start");
    }

    [Theory]
    [InlineData("Exec=Costas\n")]
    [InlineData("Exec=/home/ron/Costas-0.1.900-linux-x64/Costas\n")]
    [InlineData("Exec=\"/home/ron/My Apps/Costas-0.1.900-linux-x64/Costas\" --simulate\n")]
    [InlineData("Exec=/home/ron/Applications/CostasApp-old.AppImage\n")]
    [InlineData("Exec=/opt/costas/Costas\n")]
    public void Ensure_OperatorsOwnCostasEntry_ReplacedBecauseItStartsAnOldCopy(string exec)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(EntryPath)!);
        File.WriteAllText(EntryPath, "[Desktop Entry]\nType=Application\nName=Costas\n" + exec);

        LinuxMenuEntry.Ensure("/home/ron/CostasApp.AppImage", _icon, _home).Should().Be(EntryPath);

        File.ReadAllText(EntryPath).Should().Contain("Exec=\"/home/ron/CostasApp.AppImage\"");
    }

    [Theory]
    [InlineData("[Desktop Entry]\nName=Costas Island\nExec=/usr/bin/costas-island-game\n")]
    [InlineData("[Desktop Entry]\nName=Something\nExec=/usr/bin/firefox\n")]
    [InlineData("[Desktop Entry]\nName=Costas\n")]
    public void Ensure_EntryForSomethingElse_LeftAlone(string existing)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(EntryPath)!);
        File.WriteAllText(EntryPath, existing);

        LinuxMenuEntry.Ensure("/home/ron/CostasApp.AppImage", _icon, _home).Should().BeNull();

        File.ReadAllText(EntryPath).Should().Be(existing);
    }

    [Fact]
    public void Ensure_RenamedAppImage_OwnEntryStillUpdated()
    {
        // The marker keeps it ours even when the AppImage's file name no longer says Costas.
        LinuxMenuEntry.Ensure("/home/ron/radio.AppImage", _icon, _home);

        LinuxMenuEntry.Ensure("/home/ron/ham/ft8.AppImage", _icon, _home).Should().Be(EntryPath);

        File.ReadAllText(EntryPath).Should().Contain("Exec=\"/home/ron/ham/ft8.AppImage\"");
    }

    [Fact]
    public void Ensure_NoIcon_StillWritesTheEntry()
    {
        LinuxMenuEntry.Ensure("/home/ron/CostasApp.AppImage", Path.Combine(_home, "missing.png"), _home).Should().Be(EntryPath);

        File.Exists(IconPath).Should().BeFalse();
    }

    [Fact]
    public void Ensure_IconChanged_Refreshed()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(IconPath)!);
        File.WriteAllBytes(IconPath, [9, 9, 9]);

        LinuxMenuEntry.Ensure("/home/ron/CostasApp.AppImage", _icon, _home);

        File.ReadAllBytes(IconPath).Should().Equal(File.ReadAllBytes(_icon));
    }

    [Theory]
    [InlineData("CostasApp.AppImage")]
    [InlineData("/home/ron/Costas\nApp.AppImage")]
    [InlineData("/home/ron/Costas\rApp.AppImage")]
    public void Ensure_UnusablePath_WritesNothing(string appImage)
    {
        LinuxMenuEntry.Ensure(appImage, _icon, _home).Should().BeNull();

        File.Exists(EntryPath).Should().BeFalse();
    }

    [Fact]
    public void Ensure_FolderNotWritable_NullNotAnError()
    {
        // A file where the applications folder should be: the entry cannot be written.
        File.WriteAllText(Path.Combine(_home, "applications"), "not a folder");

        LinuxMenuEntry.Ensure("/home/ron/CostasApp.AppImage", _icon, _home).Should().BeNull();
    }

    [Theory]
    [InlineData("/home/ron/CostasApp.AppImage", "\"/home/ron/CostasApp.AppImage\"")]
    [InlineData("/home/ron/My Apps/CostasApp.AppImage", "\"/home/ron/My Apps/CostasApp.AppImage\"")]
    [InlineData("/home/ron/$HOME/a.AppImage", "\"/home/ron/\\\\$HOME/a.AppImage\"")]
    [InlineData("/home/ron/\"q\".AppImage", "\"/home/ron/\\\\\"q\\\\\".AppImage\"")]
    [InlineData("/home/ron/`x`.AppImage", "\"/home/ron/\\\\`x\\\\`.AppImage\"")]
    [InlineData("/home/ron/back\\slash.AppImage", "\"/home/ron/back\\\\\\\\slash.AppImage\"")]
    [InlineData("/home/ron/100%.AppImage", "\"/home/ron/100%%.AppImage\"")]
    public void ExecQuote_SpecialCharacters_EscapedByTheDesktopEntrySpec(string path, string expected)
    {
        LinuxMenuEntry.ExecQuote(path).Should().Be(expected);
    }

    [Theory]
    [InlineData("/home/ron/My Apps/CostasApp.AppImage")]
    [InlineData("/home/ron/\"q\" $x/CostasApp.AppImage")]
    public void MayReplace_OwnContentWithoutMarker_StillRecognisedAsCostas(string appImage)
    {
        var withoutMarker = LinuxMenuEntry.Content(appImage).Replace(LinuxMenuEntry.Marker + "\n", string.Empty, StringComparison.Ordinal);

        LinuxMenuEntry.MayReplace(withoutMarker).Should().BeTrue();
    }

    [Fact]
    public void Content_DebEntryName_SameDesktopIdSoItTakesThatEntrysPlace()
    {
        // packaging/linux/costas.desktop goes to /usr/share/applications/costas.desktop; the user's folder wins over it.
        LinuxMenuEntry.FileName.Should().Be("costas.desktop");
        LinuxMenuEntry.IconName.Should().Be("costas");
    }
}
