// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.Architecture.Tests;

/// <summary>
/// Proof that each rule would fail: real assemblies that break it (this test assembly, which uses xunit, File and
/// undocumented public types, and the App assembly, which uses Avalonia) and small in-memory examples.
/// </summary>
public class ArchitectureRuleProofTests
{
    private static readonly string Header = File.ReadAllText(Path.Combine(RepoPaths.Root, "scripts", "header.txt"));

    private static AssemblyFacts ThisAssembly() => AssemblyFacts.Read(typeof(ArchitectureRuleProofTests).Assembly.Location);

    private static AssemblyFacts Facts(params string[] typeRefs) => new("Fixture", [], typeRefs, []);

    [Fact]
    public void NonFrameworkReferences_AssemblyUsingPackages_ReportsThem()
    {
        var framework = Directory.GetFiles(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "*.dll")
            .Select(Path.GetFileNameWithoutExtension).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var found = ArchitectureRules.NonFrameworkReferences(ThisAssembly(), framework);
        found.Should().Contain("FluentAssertions");
        found.Should().NotContain("System.Runtime");
    }

    [Fact]
    public void IoUses_AssemblyReadingFiles_ReportsFile()
    {
        ArchitectureRules.IoUses(ThisAssembly(), []).Should().Contain("System.IO.File");
    }

    [Fact]
    public void IoUses_NamespaceEntry_MatchesTypesInside()
    {
        ArchitectureRules.IoUses(Facts("System.Net.Http.HttpClient", "System.Net.NetworkInformation.Ping"), [])
            .Should().BeEquivalentTo("System.Net.Http.HttpClient", "System.Net.NetworkInformation.Ping");
    }

    [Fact]
    public void IoUses_NestedTypeOfListedType_Reported()
    {
        ArchitectureRules.IoUses(Facts("System.Diagnostics.Process.Inner"), []).Should().ContainSingle();
    }

    [Fact]
    public void IoUses_SimilarNameOrPlainValue_NotReported()
    {
        ArchitectureRules.IoUses(Facts("System.IO.FileAccess", "System.IO.Stream", "System.Net.IPAddress", "System.Net.Sockets.AddressFamily"), [])
            .Should().BeEmpty();
    }

    [Fact]
    public void IoUses_AllowedType_NotReported()
    {
        ArchitectureRules.IoUses(Facts("System.Diagnostics.Process", "System.IO.File"), ["System.Diagnostics.Process"])
            .Should().Equal("System.IO.File");
    }

    [Fact]
    public void AvaloniaReferences_AppAssembly_ReportsAvalonia()
    {
        var app = AssemblyFacts.Read(RepoPaths.Assembly("Ft8Client.App"));
        ArchitectureRules.AvaloniaReferences(app.References).Should().Contain("Avalonia.Base");
    }

    [Fact]
    public void AvaloniaReferences_LookalikeName_NotReported()
    {
        ArchitectureRules.AvaloniaReferences(["AvaloniaLike", "Avalonia", "Avalonia.Desktop"])
            .Should().Equal("Avalonia", "Avalonia.Desktop");
    }

    [Fact]
    public void DeclaredReferences_WindowsPaths_ReadsProjectNamesAndPackages()
    {
        const string csproj = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectReference Include="..\Ft8Client.Data\Ft8Client.Data.csproj" />
                <PackageReference Include="Avalonia" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """;
        var (projects, packages) = ArchitectureRules.DeclaredReferences(csproj);
        projects.Should().Equal("Ft8Client.Data");
        packages.Should().Equal("Avalonia");
    }

    [Fact]
    public void UnexpectedProjectReferences_CoreReferencingData_Reported()
    {
        ArchitectureRules.UnexpectedProjectReferences("Ft8Client.Core", ["Ft8Client.Data", "System.Runtime"])
            .Should().Equal("Ft8Client.Data");
    }

    [Fact]
    public void UnexpectedProjectReferences_DataReferencingApp_ReportedByAssemblyName()
    {
        ArchitectureRules.UnexpectedProjectReferences("Ft8Client.Data", ["Ft8Client.Core", "Costas"]).Should().Equal("Costas");
    }

    [Fact]
    public void UnexpectedProjectReferences_IntegrationsReferencingData_Allowed()
    {
        ArchitectureRules.UnexpectedProjectReferences("Ft8Client.Integrations", ["Ft8Client.Core", "Ft8Client.Data"]).Should().BeEmpty();
    }

    [Fact]
    public void UndocumentedTypes_AssemblyWithoutDocs_ReportsPublicTypesOnly()
    {
        var found = ArchitectureRules.UndocumentedTypes(ThisAssembly(), new HashSet<string>());
        found.Should().Contain(typeof(ArchitectureRuleProofTests).FullName!);
        found.Should().NotContain(typeof(ArchitectureRules).FullName!, "internal types need no doc comment");
    }

    [Fact]
    public void DocumentedTypes_XmlDocFile_ReadsTypeIdsIncludingNestedAndGeneric()
    {
        const string xml = """
            <doc><members>
              <member name="T:A.B.Outer"><summary>x</summary></member>
              <member name="T:A.B.Outer.Inner`1"><summary>x</summary></member>
              <member name="M:A.B.Outer.Run"><summary>x</summary></member>
            </members></doc>
            """;
        ArchitectureRules.DocumentedTypes(xml).Should().BeEquivalentTo("A.B.Outer", "A.B.Outer.Inner`1");
    }

    [Fact]
    public void UndocumentedTypes_NestedGenericDocumented_NotReported()
    {
        var facts = new AssemblyFacts("Fixture", [], [], ["A.Outer", "A.Outer.Inner`1", "A.Missing"]);
        ArchitectureRules.UndocumentedTypes(facts, new HashSet<string> { "A.Outer", "A.Outer.Inner`1" }).Should().Equal("A.Missing");
    }

    [Fact]
    public void SampleCallsignUses_InString_Reported()
    {
        ArchitectureRules.SampleCallsignUses("var a = 1;\nvar s = \"CQ K1ABC FN42\";").Should().Equal("2: K1ABC");
    }

    [Fact]
    public void SampleCallsignUses_InLineAndBlockComments_NotReported()
    {
        const string src = """
            // K1ABC calls
            /// <summary>Title "W1AW is calling you".</summary>
            /* W1ABC
               G4ABC */ var x = 1;
            """;
        ArchitectureRules.SampleCallsignUses(src).Should().BeEmpty();
    }

    [Fact]
    public void SampleCallsignUses_AfterUrlInString_Reported()
    {
        ArchitectureRules.SampleCallsignUses("var u = \"https://example.org/W1AW\"; // fine").Should().Equal("1: W1AW");
    }

    [Fact]
    public void SampleCallsignUses_CommentMarkerInsideStrings_DoesNotHideCode()
    {
        const string src = """
            var a = @"C:\x\""//"; var b = 'K'; var c = '"'; var d = "W1AW";
            """;
        ArchitectureRules.SampleCallsignUses(src).Should().Equal("1: W1AW");
    }

    [Fact]
    public void SampleCallsignUses_InterpolatedWithNestedQuotes_ScansWholeString()
    {
        const string src = """
            var s = $"{map["key"]} // {x} K1ABC";
            var t = 1; // W1AW
            """;
        ArchitectureRules.SampleCallsignUses(src).Should().Equal("1: K1ABC");
    }

    [Fact]
    public void SampleCallsignUses_RawString_Reported()
    {
        var src = "var s = \"\"\"\n  // not a comment W1ABC\n  \"\"\";\n// G4ABC";
        ArchitectureRules.SampleCallsignUses(src).Should().Equal("2: W1ABC");
    }

    [Fact]
    public void SampleCallsignUses_PartOfLongerToken_NotReported()
    {
        ArchitectureRules.SampleCallsignUses("var s = \"K1ABCD XK1ABC K1ABC/P\";").Should().Equal("1: K1ABC");
    }

    [Fact]
    public void SampleCallsignUses_AllowedCall_NotReported()
    {
        ArchitectureRules.SampleCallsignUses("var s = \"K1ABC W1AW\";", ["K1ABC"]).Should().Equal("1: W1AW");
    }

    [Fact]
    public void HasHeader_FileWithoutHeader_False()
    {
        ArchitectureRules.HasHeader("namespace X;\n", Header).Should().BeFalse();
    }

    [Fact]
    public void HasHeader_HeaderAfterByteOrderMarkAndCrLf_True()
    {
        ArchitectureRules.HasHeader("\uFEFF" + Header.Replace("\n", "\r\n", StringComparison.Ordinal) + "namespace X;", Header).Should().BeTrue();
    }

    [Fact]
    public void HasHeader_EmptyFile_False()
    {
        ArchitectureRules.HasHeader("", Header).Should().BeFalse();
    }
}
