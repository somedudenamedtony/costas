// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.Architecture.Tests;

/// <summary>The real source tree and built assemblies against the CLAUDE.md layout rules.</summary>
public class ArchitectureTests
{
    // Existing I/O uses in Core, each with the reason it is allowed. Keep this short; new I/O belongs outside Core.
    private static readonly string[] CoreIoAllowList =
    [
        // IProcessGuard.Adopt(Process) takes a process another project started; Core itself never starts or reads one.
        "System.Diagnostics.Process",
    ];

    // Sample calls a source file may use outside comments, by path under the repository, each with the reason.
    private static readonly Dictionary<string, string[]> SampleCallsignAllowList = new(StringComparer.Ordinal)
    {
        // A stand-in other station, used only to check that the operator's own messages encode exactly; never shown
        // or sent.
        ["src/Ft8Client.Core/Contacts/OutgoingMessages.cs"] = ["K1ABC"],
    };

    public static TheoryData<string> SourceProjects() => new(RepoPaths.Projects.Keys);

    private static HashSet<string> FrameworkAssemblies()
    {
        var dir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        return Directory.GetFiles(dir, "*.dll").Select(Path.GetFileNameWithoutExtension).OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
    }

    [Fact]
    public void CoreAssembly_References_OnlyBaseClassLibrary()
    {
        var core = AssemblyFacts.Read(RepoPaths.Assembly("Ft8Client.Core"));
        ArchitectureRules.NonFrameworkReferences(core, FrameworkAssemblies()).Should().BeEmpty(
            "Core references nothing but the base class library (CLAUDE.md)");
    }

    [Fact]
    public void CoreProject_DeclaredReferences_None()
    {
        var (projects, packages) = ArchitectureRules.DeclaredReferences(File.ReadAllText(RepoPaths.ProjectFile("Ft8Client.Core")));
        projects.Should().BeEmpty();
        packages.Should().BeEmpty();
    }

    [Fact]
    public void CoreAssembly_IoTypes_NoneOutsideAllowList()
    {
        var core = AssemblyFacts.Read(RepoPaths.Assembly("Ft8Client.Core"));
        ArchitectureRules.IoUses(core, CoreIoAllowList).Should().BeEmpty(
            "Core is domain logic with no I/O (CLAUDE.md); file, network and process work belongs in another project");
    }

    [Theory]
    [MemberData(nameof(SourceProjects))]
    public void Project_AvaloniaReferences_OnlyInApp(string project)
    {
        if (project == "Ft8Client.App") return;
        var assembly = AssemblyFacts.Read(RepoPaths.Assembly(project));
        var (_, packages) = ArchitectureRules.DeclaredReferences(File.ReadAllText(RepoPaths.ProjectFile(project)));
        ArchitectureRules.AvaloniaReferences(assembly.References).Should().BeEmpty("App is the only project that references Avalonia");
        ArchitectureRules.AvaloniaReferences(packages).Should().BeEmpty("App is the only project that references Avalonia");
    }

    [Theory]
    [MemberData(nameof(SourceProjects))]
    public void Project_References_MatchAllowList(string project)
    {
        var (declared, _) = ArchitectureRules.DeclaredReferences(File.ReadAllText(RepoPaths.ProjectFile(project)));
        var compiled = AssemblyFacts.Read(RepoPaths.Assembly(project)).References;
        ArchitectureRules.UnexpectedProjectReferences(project, declared.Concat(compiled)).Should().BeEmpty(
            "a new project reference changes the layout; add it to ArchitectureRules.AllowedProjectReferences on purpose");
    }

    [Fact]
    public void CorePublicTypes_DocComments_AllPresent()
    {
        var core = AssemblyFacts.Read(RepoPaths.Assembly("Ft8Client.Core"));
        var xml = Path.ChangeExtension(RepoPaths.Assembly("Ft8Client.Core"), ".xml");
        File.Exists(xml).Should().BeTrue("Core generates its XML doc file");
        core.VisibleTypes.Should().NotBeEmpty();
        ArchitectureRules.UndocumentedTypes(core, ArchitectureRules.DocumentedTypes(File.ReadAllText(xml))).Should().BeEmpty(
            "public types in Core have XML doc comments (CLAUDE.md conventions)");
    }

    [Fact]
    public void SourceFiles_SampleCallsigns_NoneOutsideComments()
    {
        var files = SourceFiles(RepoPaths.Src).ToList();
        files.Should().NotBeEmpty();
        var found = files
            .Select(f => (Path: Path.GetRelativePath(RepoPaths.Root, f).Replace('\\', '/'), Full: f))
            .SelectMany(f => ArchitectureRules.SampleCallsignUses(File.ReadAllText(f.Full), SampleCallsignAllowList.GetValueOrDefault(f.Path))
                .Select(hit => f.Path + ":" + hit))
            .ToList();
        found.Should().BeEmpty("sample callsigns live under samples/ and the test projects only (CLAUDE.md rule 8)");
    }

    [Fact]
    public void CSharpFiles_FirstLine_IsGplHeader()
    {
        var header = File.ReadAllText(Path.Combine(RepoPaths.Root, "scripts", "header.txt"));
        var files = new[] { "src", "tests", "tools" }
            .SelectMany(d => SourceFiles(Path.Combine(RepoPaths.Root, d)))
            .ToList();
        files.Should().HaveCountGreaterThan(100);
        files.Where(f => !ArchitectureRules.HasHeader(File.ReadAllText(f), header))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .Should().BeEmpty("each source file starts with the GPLv3 short header (run scripts/headers.sh to add it)");
    }

    // Every .cs file under a folder, leaving out build output.
    private static IEnumerable<string> SourceFiles(string root) =>
        Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f =>
            {
                var parts = Path.GetRelativePath(root, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return !parts.Contains("obj") && !parts.Contains("bin");
            });
}
