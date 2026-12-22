// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Ft8Client.Architecture.Tests;

/// <summary>What one compiled assembly references and declares, read from its metadata without loading it.</summary>
internal sealed record AssemblyFacts(
    string Name,
    IReadOnlyList<string> References,
    IReadOnlyList<string> TypeReferences,
    IReadOnlyList<string> VisibleTypes)
{
    /// <summary>Reads the facts from an assembly file.</summary>
    public static AssemblyFacts Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();

        var references = md.AssemblyReferences
            .Select(h => md.GetString(md.GetAssemblyReference(h).Name))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        var typeRefs = md.TypeReferences
            .Select(h => TypeReferenceName(md, md.GetTypeReference(h)))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        var visible = new List<string>();
        foreach (var h in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(h);
            if (IsVisible(md, type)) visible.Add(TypeDefinitionName(md, type));
        }
        visible.Sort(StringComparer.Ordinal);

        return new AssemblyFacts(md.GetString(md.GetAssemblyDefinition().Name), references, typeRefs, visible);
    }

    // A type outside the assembly, as Namespace.Name (nested types as Namespace.Outer.Inner).
    private static string TypeReferenceName(MetadataReader md, TypeReference type)
    {
        var name = md.GetString(type.Name);
        if (type.ResolutionScope.Kind == HandleKind.TypeReference)
            return TypeReferenceName(md, md.GetTypeReference((TypeReferenceHandle)type.ResolutionScope)) + "." + name;
        var ns = md.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    // The name as an XML doc comment ID writes it after "T:": Namespace.Outer.Inner, with the generic arity suffix.
    private static string TypeDefinitionName(MetadataReader md, TypeDefinition type)
    {
        var name = md.GetString(type.Name);
        var declaring = type.GetDeclaringType();
        if (!declaring.IsNil) return TypeDefinitionName(md, md.GetTypeDefinition(declaring)) + "." + name;
        var ns = md.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    // Public, or nested public/protected inside a visible type. Compiler-made types (names with < or the <Module>
    // pseudo-type) are never visible to callers, so they don't count.
    private static bool IsVisible(MetadataReader md, TypeDefinition type)
    {
        var name = md.GetString(type.Name);
        if (name.Contains('<', StringComparison.Ordinal)) return false;
        var access = type.Attributes & TypeAttributes.VisibilityMask;
        var declaring = type.GetDeclaringType();
        if (declaring.IsNil) return access == TypeAttributes.Public;
        var nestedVisible = access is TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem;
        return nestedVisible && IsVisible(md, md.GetTypeDefinition(declaring));
    }
}
