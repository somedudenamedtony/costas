// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using System.Diagnostics;
using System.Text.RegularExpressions;
using Ft8Client.App.Remote;
using FluentAssertions;
using Xunit;

namespace Ft8Client.App.Tests;

/// <summary>
/// Runs one of the phone page's own functions, taken out of the shipped index.html, under node. Tests skip where node
/// is not installed.
/// </summary>
internal static class RemotePageScript
{
    internal static string Page()
    {
        using var s = typeof(RemoteServer).Assembly.GetManifestResourceStream("Ft8Client.App.Remote.index.html")!;
        return new StreamReader(s).ReadToEnd();
    }

    // Takes one top-level function out of the page by name and runs it, with the given code after it, under node.
    internal static string Run(string function, string code)
    {
        var node = FindNode();
        Assert.SkipWhen(node is null, "node is not installed.");
        var html = Page();
        var m = FunctionRegex(function).Match(html);
        m.Success.Should().BeTrue($"index.html should define {function}");
        var file = Path.Combine(Path.GetTempPath(), $"costas-page-{Guid.NewGuid():N}.js");
        File.WriteAllText(file, m.Value + "\n" + code + "\n");
        try
        {
            using var p = Process.Start(new ProcessStartInfo(node!, [file])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            })!;
            var errTask = p.StandardError.ReadToEndAsync();
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(30_000).Should().BeTrue();
            p.ExitCode.Should().Be(0, errTask.Result);
            return output.Trim();
        }
        finally
        {
            File.Delete(file);
        }
    }

    // A top-level function runs from its "function name(" line to the first line that is just "}".
    internal static Regex FunctionRegex(string name) =>
        new($@"^function {Regex.Escape(name)}\(.*?^\}}\r?$", RegexOptions.Multiline | RegexOptions.Singleline);

    internal static string? FindNode()
    {
        var name = OperatingSystem.IsWindows() ? "node.exe" : "node";
        return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)
            .Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
    }
}
