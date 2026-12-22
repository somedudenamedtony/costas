// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Architecture.Tests;

/// <summary>Finds the repository and the built assemblies the rules read.</summary>
internal static class RepoPaths
{
    /// <summary>The source projects whose assemblies the rules check, by assembly file name (without .dll).</summary>
    public static readonly IReadOnlyDictionary<string, string> Projects = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Ft8Client.Core"] = "Ft8Client.Core",
        ["Ft8Client.Audio"] = "Ft8Client.Audio",
        ["Ft8Client.Decoding"] = "Ft8Client.Decoding",
        ["Ft8Client.Rig"] = "Ft8Client.Rig",
        ["Ft8Client.Data"] = "Ft8Client.Data",
        ["Ft8Client.Integrations"] = "Ft8Client.Integrations",
        ["Ft8Client.Modems"] = "Ft8Client.Modems",
        ["Ft8Client.App"] = "Costas",
        ["Ft8Client.UpdateSplash"] = "CostasUpdateSplash",
    };

    private static readonly Lazy<string> RootLazy = new(FindRoot);

    /// <summary>The folder holding Ft8Client.sln.</summary>
    public static string Root => RootLazy.Value;

    /// <summary>The src folder.</summary>
    public static string Src => Path.Combine(Root, "src");

    /// <summary>The csproj of a source project, by project name.</summary>
    public static string ProjectFile(string project) => Path.Combine(Src, project, project + ".csproj");

    /// <summary>The built assembly of a source project, copied into this test project's output by its project reference.</summary>
    public static string Assembly(string project) => Path.Combine(AppContext.BaseDirectory, Projects[project] + ".dll");

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Ft8Client.sln"))) return dir.FullName;
        throw new InvalidOperationException("Ft8Client.sln not found above " + AppContext.BaseDirectory);
    }
}
