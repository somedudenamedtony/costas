// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.Data.Radios;

namespace Ft8Client.Data.Tests;

public sealed class RadioFoldersTests : IDisposable
{
    private readonly string _base = Directory.CreateTempSubdirectory("costas-radios-").FullName;

    public void Dispose() => Directory.Delete(_base, true);

    [Fact]
    public void RootFor_MainRadio_IsTheMainFolder() => new RadioFolders(_base).RootFor(null).Should().Be(_base);

    [Fact]
    public void RootFor_NamedRadio_IsUnderRadios() =>
        new RadioFolders(_base).RootFor("IC-9700").Should().Be(Path.Combine(_base, RadioFolders.FolderName, "IC-9700"));

    [Theory]
    [InlineData("..")]
    [InlineData("../other")]
    [InlineData("")]
    public void RootFor_NameNotAllowed_Throws(string name)
    {
        var act = () => new RadioFolders(_base).RootFor(name);
        act.Should().Throw<ArgumentException>("a name like that could reach outside the radios folder");
    }

    [Fact]
    public void List_NoRadiosFolder_Empty() => new RadioFolders(_base).List().Should().BeEmpty();

    [Fact]
    public void List_Folders_SortedWithBadNamesLeftOut()
    {
        foreach (var n in new[] { "ic-9700", "FT-710", "bad name.", "IC-7300" }) Directory.CreateDirectory(Path.Combine(_base, RadioFolders.FolderName, n));
        File.WriteAllText(Path.Combine(_base, RadioFolders.FolderName, "notes.txt"), "a file, not a radio");

        new RadioFolders(_base).List().Should().Equal("FT-710", "IC-7300", "ic-9700");
    }

    [Fact]
    public void Find_OtherLetterCase_GivesTheFolderName()
    {
        Directory.CreateDirectory(Path.Combine(_base, RadioFolders.FolderName, "IC-9700"));
        var folders = new RadioFolders(_base);

        folders.Find("ic-9700").Should().Be("IC-9700");
        folders.Find(" IC-9700 ").Should().Be("IC-9700");
        folders.Find("IC-705").Should().BeNull();
    }
}
