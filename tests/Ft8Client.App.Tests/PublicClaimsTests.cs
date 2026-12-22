// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.App.Tests;

/// <summary>
/// Keeps public claims backed by the code: phrases that promised more than Costas can show (decode parity with
/// WSJT-X, never transmitting on its own once Auto-call exists) must not creep back into the README, the manual or
/// the website.
/// </summary>
public class PublicClaimsTests
{
    private static readonly string[] Overclaims =
    [
        "decodes as well",
        "sounds identical",
        "never transmits without you",
        "same decoder as WSJT-X",
        "uses the same decoder",
        "Tested design target",
    ];

    private static IEnumerable<string> PublicFiles()
    {
        yield return Path.Combine(TestPaths.RepoRoot, "README.md");
        foreach (var dir in new[] { "manual", "manual-theme" })
        {
            var root = Path.Combine(TestPaths.RepoRoot, dir);
            if (!Directory.Exists(root)) continue;
            foreach (var f in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
                if (f.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                    yield return f;
        }
    }

    [Fact]
    public void PublicPages_Overclaims_NoneFound()
    {
        var files = PublicFiles().ToList();
        files.Should().Contain(f => f.EndsWith("introduction.md", StringComparison.Ordinal), "the manual is part of the check");

        var found = (from f in files
                     let text = File.ReadAllText(f).Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ')
                     from claim in Overclaims
                     where text.Contains(claim, StringComparison.OrdinalIgnoreCase)
                     select Path.GetRelativePath(TestPaths.RepoRoot, f) + ": " + claim).ToList();

        found.Should().BeEmpty("public claims must be backed by the code, a test or a real-radio report");
    }

    [Fact]
    public void PublicPages_ClaimSplitAcrossLines_StillFound()
    {
        // The README wraps at 120 columns, so a claim can be split by a line break; the check joins lines first.
        var text = "it never transmits\nwithout you".Replace('\n', ' ');
        Overclaims.Any(c => text.Contains(c, StringComparison.OrdinalIgnoreCase)).Should().BeTrue();
    }

    [Fact]
    public void SetupPage_RadiosTable_ListsTheAuthorsRadio()
    {
        var setup = File.ReadAllText(Path.Combine(TestPaths.RepoRoot, "manual", "setup.md"));
        setup.Should().Contain("### Radios people use with Costas");
        setup.Should().Contain("| Yaesu FT-710 |");
    }
}
