// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Ft8Client.Architecture.Tests;

/// <summary>
/// The CLAUDE.md layout rules as plain checks over facts (assembly references, type references, source text). Each
/// returns the violations it finds, so a test can show both that the real code passes and that a broken example fails.
/// </summary>
internal static partial class ArchitectureRules
{
    /// <summary>The Ft8Client projects each source project may reference. A new reference has to be added here on purpose.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> AllowedProjectReferences = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Ft8Client.Core"] = [],
        ["Ft8Client.Audio"] = ["Ft8Client.Core"],
        ["Ft8Client.Decoding"] = ["Ft8Client.Core"],
        ["Ft8Client.Rig"] = ["Ft8Client.Core"],
        ["Ft8Client.Data"] = ["Ft8Client.Core"],
        ["Ft8Client.Modems"] = ["Ft8Client.Core"],
        ["Ft8Client.Integrations"] = ["Ft8Client.Core", "Ft8Client.Data"],
        ["Ft8Client.App"] =
        [
            "Ft8Client.Core", "Ft8Client.Audio", "Ft8Client.Decoding", "Ft8Client.Rig", "Ft8Client.Data",
            "Ft8Client.Integrations", "Ft8Client.Modems",
        ],
        ["Ft8Client.UpdateSplash"] = [],
    };

    /// <summary>
    /// Types (or, ending in a dot, whole namespaces) that mean file, network or process I/O. Plain network values such
    /// as System.Net.IPAddress and AddressFamily are data, not I/O, so they are not listed.
    /// </summary>
    public static readonly string[] IoTypes =
    [
        "System.IO.File", "System.IO.Directory", "System.IO.FileStream", "System.IO.FileInfo", "System.IO.DirectoryInfo",
        "System.IO.FileSystemInfo", "System.IO.FileSystemWatcher", "System.IO.DriveInfo",
        "System.Diagnostics.Process", "System.Diagnostics.ProcessStartInfo",
        "System.Net.Http.", "System.Net.Sockets.Socket", "System.Net.Sockets.TcpClient", "System.Net.Sockets.TcpListener",
        "System.Net.Sockets.UdpClient", "System.Net.Sockets.NetworkStream", "System.Net.Dns", "System.Net.HttpListener",
        "System.Net.WebClient", "System.Net.WebRequest", "System.Net.NetworkInformation.", "System.Net.Security.",
        "System.Net.WebSockets.", "System.Net.Quic.", "System.Net.Mail.",
    ];

    /// <summary>
    /// Sample callsigns that belong in samples/ and the tests only (CLAUDE.md rule 8). Comments may use them to show a
    /// format; code and strings may not.
    /// </summary>
    public static readonly string[] SampleCallsigns =
    [
        "K1ABC", "W1ABC", "W1AW", "N0CALL", "NOCALL", "G4ABC", "DL1ABC", "JA1ABC", "VK2ABC", "VE3ABC", "K7AAA", "AA1AA",
        "W7LIT", "DF2RG", "VK4JE", "PE1LIF",
    ];

    /// <summary>Assembly references that are not part of the .NET base class library.</summary>
    public static IReadOnlyList<string> NonFrameworkReferences(AssemblyFacts assembly, ISet<string> frameworkAssemblies) =>
        assembly.References.Where(r => !frameworkAssemblies.Contains(r)).ToList();

    /// <summary>Type references that do I/O, less the named exceptions.</summary>
    public static IReadOnlyList<string> IoUses(AssemblyFacts assembly, IReadOnlyCollection<string> allowed) =>
        assembly.TypeReferences
            .Where(t => IoTypes.Any(io => io.EndsWith('.') ? t.StartsWith(io, StringComparison.Ordinal) : t == io || t.StartsWith(io + ".", StringComparison.Ordinal)))
            .Where(t => !allowed.Contains(t))
            .ToList();

    /// <summary>Avalonia assemblies an assembly references.</summary>
    public static IReadOnlyList<string> AvaloniaReferences(IEnumerable<string> references) =>
        references.Where(r => r == "Avalonia" || r.StartsWith("Avalonia.", StringComparison.Ordinal)).ToList();

    /// <summary>The project and package references a csproj declares, by file name without extension and package id.</summary>
    public static (IReadOnlyList<string> Projects, IReadOnlyList<string> Packages) DeclaredReferences(string csprojXml)
    {
        var doc = XDocument.Parse(csprojXml);
        var projects = doc.Descendants("ProjectReference")
            .Select(e => (string?)e.Attribute("Include") ?? "")
            .Select(p => Path.GetFileNameWithoutExtension(p.Replace('\\', '/')))
            .ToList();
        var packages = doc.Descendants("PackageReference")
            .Select(e => (string?)e.Attribute("Include") ?? "")
            .ToList();
        return (projects, packages);
    }

    /// <summary>Ft8Client references a project has that its allow-list does not name.</summary>
    public static IReadOnlyList<string> UnexpectedProjectReferences(string project, IEnumerable<string> references) =>
        references
            .Where(r => r.StartsWith("Ft8Client.", StringComparison.Ordinal) || r is "Costas" or "CostasUpdateSplash")
            .Where(r => !AllowedProjectReferences[project].Contains(r, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>The type IDs (without the T: prefix) an XML doc file documents.</summary>
    public static ISet<string> DocumentedTypes(string xmlDocFile) =>
        XDocument.Parse(xmlDocFile).Descendants("member")
            .Select(m => (string?)m.Attribute("name") ?? "")
            .Where(n => n.StartsWith("T:", StringComparison.Ordinal))
            .Select(n => n[2..])
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>Visible types with no doc comment.</summary>
    public static IReadOnlyList<string> UndocumentedTypes(AssemblyFacts assembly, ISet<string> documented) =>
        assembly.VisibleTypes.Where(t => !documented.Contains(t)).ToList();

    /// <summary>Sample callsigns used outside comments, as "line: call", less the calls a file is allowed.</summary>
    public static IReadOnlyList<string> SampleCallsignUses(string csharpSource, IReadOnlyCollection<string>? allowed = null)
    {
        var code = SourceText.WithoutComments(csharpSource);
        var found = new List<string>();
        foreach (Match m in CallsignToken().Matches(code))
        {
            if (!SampleCallsigns.Contains(m.Value, StringComparer.Ordinal)) continue;
            if (allowed is not null && allowed.Contains(m.Value)) continue;
            var line = 1 + code.AsSpan(0, m.Index).Count('\n');
            found.Add(line + ": " + m.Value);
        }
        return found;
    }

    /// <summary>True when the file's first line is the first line of the GPL header (a byte order mark is ignored).</summary>
    public static bool HasHeader(string fileText, string headerText) =>
        SourceText.FirstLine(fileText) == SourceText.FirstLine(headerText);

    [GeneratedRegex("(?<![A-Za-z0-9])[A-Z0-9]{3,8}(?![A-Za-z0-9])")]
    private static partial Regex CallsignToken();
}
