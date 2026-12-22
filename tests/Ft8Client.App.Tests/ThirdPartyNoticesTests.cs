// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ft8Client.App.Views;

namespace Ft8Client.App.Tests;

/// <summary>
/// THIRD-PARTY-NOTICES.txt names every package and native program Costas ships, with the versions it ships, and the
/// app shows it. scripts/sbom.sh generates the file; CI also checks it is up to date on Linux, and these tests catch a
/// new or updated package without a notice on every platform.
/// </summary>
public class ThirdPartyNoticesTests
{
    private static string Root => TestPaths.RepoRoot;
    private static string Notices => File.ReadAllText(Path.Combine(Root, "THIRD-PARTY-NOTICES.txt")).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The direct package references of every src project, as (id, version).</summary>
    internal static IReadOnlyList<(string Id, string Version)> PackageReferences() =>
        Directory.GetFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories)
            .SelectMany(f => XDocument.Load(f).Descendants("PackageReference"))
            .Select(e => ((string?)e.Attribute("Include") ?? "", (string?)e.Attribute("Version") ?? ""))
            .Distinct()
            .ToList();

    /// <summary>The (name, version) pairs that have no "Name Version" entry line in the notices text.</summary>
    internal static IReadOnlyList<string> MissingEntries(string notices, IEnumerable<(string Name, string Version)> parts)
    {
        var lines = notices.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToHashSet(StringComparer.Ordinal);
        return parts.Where(p => !lines.Contains($"{p.Name} {p.Version}")).Select(p => $"{p.Name} {p.Version}").ToList();
    }

    private static JsonElement NativeComponents()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "third_party", "native-components.json")));
        return doc.RootElement.GetProperty("components").Clone();
    }

    [Fact]
    public void Notices_EveryPackageReference_HasEntryWithItsVersion()
    {
        var packages = PackageReferences();
        packages.Should().Contain(p => p.Id == "Avalonia", "the scan reads the src projects");
        MissingEntries(Notices, packages).Should().BeEmpty(
            "every package Costas ships needs a notice; run scripts/sbom.sh --write-notices after adding or updating one");
    }

    [Fact]
    public void Notices_EveryNativeComponent_HasEntry()
    {
        var native = NativeComponents().EnumerateArray()
            .Select(c => (c.GetProperty("name").GetString()!, c.GetProperty("version").GetString()!)).ToList();
        native.Select(n => n.Item1).Should().Contain(["WSJT-X", "Hamlib"]);
        MissingEntries(Notices, native).Should().BeEmpty();
    }

    [Fact]
    public void MissingEntries_PackageNotListed_Reported()
    {
        MissingEntries("Notices\n\nDapper 2.1.89\n  Licence: Apache-2.0\n", [("Dapper", "2.1.89"), ("NewPackage", "1.0.0")])
            .Should().Equal("NewPackage 1.0.0");
    }

    [Fact]
    public void MissingEntries_OlderVersionListed_Reported()
    {
        MissingEntries("Dapper 2.1.88\r\n", [("Dapper", "2.1.89")]).Should().Equal("Dapper 2.1.89");
    }

    [Fact]
    public void MissingEntries_NameOnlyInsideAnotherLine_Reported()
    {
        // "Serilog 4.4.0" appearing inside a longer line (another package's description) is not an entry.
        MissingEntries("Serilog.Sinks.File 7.0.0 needs Serilog 4.4.0\n", [("Serilog", "4.4.0")]).Should().Equal("Serilog 4.4.0");
    }

    [Fact]
    public void NativeComponents_Versions_MatchTheFetchScripts()
    {
        var fetch = File.ReadAllText(Path.Combine(Root, "third_party", "fetch.ps1"));
        var linux = File.ReadAllText(Path.Combine(Root, "scripts", "build-linux.sh"));
        string Param(string name) => Regex.Match(fetch, @"\$" + name + @"\s*=\s*'([^']+)'").Groups[1].Value;
        var wsjtxWindows = Param("WsjtxVersion");
        var wsjtxLinux = Regex.Match(linux, @"^wsjtx_version=(\S+)", RegexOptions.Multiline).Groups[1].Value;
        var hamlib = Param("HamlibVersion");
        var hamlibNewer = Param("HamlibNewerVersion");
        new[] { wsjtxWindows, wsjtxLinux, hamlib, hamlibNewer }.Should().NotContain(string.Empty, "the scripts' version pins are found");

        var native = NativeComponents().EnumerateArray()
            .Select(c => c.GetProperty("name").GetString() + " " + c.GetProperty("version").GetString()).ToList();
        native.Should().Contain([$"WSJT-X {wsjtxWindows}", $"WSJT-X {wsjtxLinux}", $"Hamlib {hamlib}", $"Hamlib {hamlibNewer}"],
            "the SBOM and notices must name the versions the installer and Linux packages actually ship");
    }

    [Fact]
    public void NativeComponents_Hashes_MatchThePinnedDownloads()
    {
        var pinned = Regex.Matches(File.ReadAllText(Path.Combine(Root, "third_party", "fetch.ps1")), @"'[^']+'\s*=\s*'([0-9a-f]{64})'")
            .Select(m => m.Groups[1].Value)
            .Append(Regex.Match(File.ReadAllText(Path.Combine(Root, "scripts", "build-linux.sh")), @"^wsjtx_sha256=([0-9a-f]{64})", RegexOptions.Multiline).Groups[1].Value)
            .ToList();
        pinned.Should().HaveCount(4);
        var listed = NativeComponents().EnumerateArray()
            .SelectMany(c => c.GetProperty("hashes").EnumerateArray().Select(h => h.GetProperty("content").GetString()!))
            .ToList();
        listed.Should().BeEquivalentTo(pinned);
    }

    [Fact]
    public void NativeComponents_EachHasLicenceAndSourceOffer()
    {
        foreach (var c in NativeComponents().EnumerateArray())
        {
            c.GetProperty("licenses").GetArrayLength().Should().BePositive();
            c.GetProperty("externalReferences").EnumerateArray()
                .Should().Contain(r => r.GetProperty("type").GetString() == "source-distribution"
                                       && r.GetProperty("url").GetString()!.StartsWith("https://", StringComparison.Ordinal),
                    "GPLv3 section 6 needs a source offer for every GPL program shipped");
        }
    }

    [Fact]
    public void NoticesFile_CopiedBesideTheApp()
    {
        File.Exists(Path.Combine(AppContext.BaseDirectory, AboutWindow.NoticesFile)).Should().BeTrue(
            "the App project copies THIRD-PARTY-NOTICES.txt to its output, so the installer and Linux packages ship it");
    }

    [Fact]
    public void NoticesText_FilePresent_ReturnsItsText()
    {
        var dir = Directory.CreateTempSubdirectory("costas-notices-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, AboutWindow.NoticesFile), "Dapper 2.1.89\n");
            AboutWindow.NoticesText(dir.FullName).Should().Be("Dapper 2.1.89\n");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void NoticesText_FileMissing_SaysWhereToReadIt()
    {
        var dir = Directory.CreateTempSubdirectory("costas-notices-");
        try
        {
            AboutWindow.NoticesText(dir.FullName).Should().Contain("missing").And.Contain("https://github.com/");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void NoticesText_FolderMissing_SaysWhereToReadIt()
    {
        AboutWindow.NoticesText(Path.Combine(Path.GetTempPath(), "costas-no-such-folder-" + Guid.NewGuid().ToString("N")))
            .Should().Contain("https://github.com/");
    }
}
