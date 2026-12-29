// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.Data.Database;

namespace Ft8Client.App.Tests;

/// <summary>
/// No test clears every SQLite pool. Test classes run in parallel, and in Microsoft.Data.Sqlite 10 clearing all pools can
/// close a connection another test is opening on its own file: that test then fails with "Cannot access a disposed
/// object. Object name: 'SQLitePCL.sqlite3'" (seen on Windows CI in SetupWsjtxTests, 2026-12-25). A test releases its
/// own files with <see cref="SqliteDatabase.ReleasePool"/>.
/// </summary>
public class SqlitePoolRuleTests
{
    [Fact]
    public void ClearAllPools_AnyTest_NotCalled()
    {
        var folder = Path.Combine(TestPaths.RepoRoot, "tests");
        var call = "ClearAllPools" + "(";
        var offenders = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains(call, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(folder, f))
            .ToList();
        offenders.Should().BeEmpty("clearing every pool breaks other tests running at the same time; use SqliteDatabase.ReleasePool");
    }

    [Fact]
    public void ReleasePool_DatabaseUsed_FileCanBeDeletedAndReopened()
    {
        var dir = Directory.CreateTempSubdirectory("costas-releasepool");
        try
        {
            var path = Path.Combine(dir.FullName, "costas.db");
            var db = new SqliteDatabase(path);
            using (var c = db.Open()) SqliteDatabase.Version(c).Should().BeGreaterThan(0);

            SqliteDatabase.ReleasePool(path);

            // On Windows a pooled connection holds the file open; once released it can go.
            File.Delete(path);
            File.Delete(path + "-wal");
            File.Delete(path + "-shm");
            File.Exists(path).Should().BeFalse();
            var again = new SqliteDatabase(path);
            using (var c = again.Open()) SqliteDatabase.Version(c).Should().Be(SqliteDatabase.LatestVersion, "a fresh file is made and migrated");
            SqliteDatabase.ReleasePool(path);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
