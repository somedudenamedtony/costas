// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text;
using Ft8Client.Core.History;
using Ft8Client.Data.Journal;
using Ft8Client.Data.Wsjtx;

namespace Ft8Client.Data.Tests;

public sealed class AllTxtImporterTests : IDisposable
{
    private const string Ft8 = "181201_180245    14.074 Rx FT8     12  0.1  600 KV4ZY NX8G 539 OH";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "costas-alltxt-" + Guid.NewGuid().ToString("N"));

    private string Journal => Path.Combine(_dir, "journal");

    private string Wsjtx => Path.Combine(_dir, "WSJT-X");

    public AllTxtImporterTests() => Directory.CreateDirectory(Wsjtx);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private string Source(string name, string text)
    {
        var path = Path.Combine(Wsjtx, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static string Line(DateTime utc, int n, string mode = "FT8") =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{utc:yyMMdd_HHmmss}    14.074 Rx {mode,-6}{-n % 20,5}  0.1 {n % 3000,4} CQ K{n}AB FN42");

    private List<string> JournalLines() => new DecodeJournal(Journal).ReadLines(TestContext.Current.CancellationToken).ToList();

    private AllTxtImportResult Run(params string[] files) => new AllTxtImporter(Journal).Import(files, null, TestContext.Current.CancellationToken);

    [Fact]
    public void Import_FileWrittenByWsjtx_EveryLineInTheJournalAndReadable()
    {
        var file = Path.Combine(TestPaths.Samples, "wsjtx", "ALL.TXT");
        var expected = File.ReadAllLines(file);

        var r = new AllTxtImporter(Journal).Import([file], null, TestContext.Current.CancellationToken);

        r.Completed.Should().BeTrue();
        r.Imported.Should().Be(expected.Length);
        r.OtherModes.Should().Be(0);
        r.NotUnderstood.Should().Be(0);
        File.Exists(Path.Combine(Journal, "decodes-2018-12-wsjtx.txt")).Should().BeTrue();
        var lines = JournalLines();
        lines.Should().Equal(expected);
        var history = new ReceiveHistory(Reference.ReferenceData.LoadCountries());
        foreach (var l in lines) JournalLine.TryParse(l, out _).Should().BeTrue(l);
        foreach (var l in lines) history.AddLine(l);
        history.Countries.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Import_MixedFile_OtherModesAndOldLayoutCountedNotCopied()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var text = string.Join("\n",
            "2019-Jan-01 1200  14.076 MHz  JT65",
            "120015 -12  0.2 1234 #  CQ K1ABC FN42",
            Line(t, 1),
            Line(t, 2, "FT4"),
            Line(t, 3, "JT65"),
            Line(t, 4, "FT8_SH"),
            Line(t, 5, "FT2"),
            "250601_120000    14.074 Tx FT8      0  0.0 1500 K1AB W7XYZ DN40",
            "",
            "   ") + "\n";
        var r = Run(Source("ALL.TXT", text));

        r.Imported.Should().Be(4);
        r.OtherModes.Should().Be(2);
        r.NotUnderstood.Should().Be(2);
        r.Files.Single().Unsupported.Should().BeFalse();
        JournalLines().Should().HaveCount(4).And.Contain(l => l.Contains(" Tx FT8 ")).And.Contain(l => l.Contains(" Rx FT2 "));
    }

    [Fact]
    public void Import_OldLayoutOnly_FileListedUnsupported()
    {
        var r = Run(Source("2017-ALL.TXT", "2017-Jan-01 1200  14.076 MHz  JT65\n120015 -12  0.2 1234 #  CQ K1ABC FN42\n"));
        r.Files.Single().Unsupported.Should().BeTrue();
        r.Imported.Should().Be(0);
        JournalLines().Should().BeEmpty();
    }

    [Fact]
    public void Import_LinesSortedIntoMonthFiles()
    {
        var file = Source("ALL.TXT", Line(new DateTime(2025, 1, 31, 23, 59, 45, DateTimeKind.Utc), 1) + "\n"
                                     + Line(new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc), 2) + "\n");
        Run(file);
        File.ReadAllLines(Path.Combine(Journal, "decodes-2025-01-wsjtx.txt")).Should().ContainSingle();
        File.ReadAllLines(Path.Combine(Journal, "decodes-2025-02-wsjtx.txt")).Should().ContainSingle();
    }

    [Fact]
    public void Import_Again_NothingTwiceAndOnlyNewLinesAdded()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var file = Source("ALL.TXT", Line(t, 1) + "\n" + Line(t, 2) + "\n");
        Run(file).Imported.Should().Be(2);
        Run(file).Imported.Should().Be(0);
        File.AppendAllText(file, Line(t.AddSeconds(15), 3) + "\n");

        Run(file).Imported.Should().Be(1);

        JournalLines().Should().HaveCount(3).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void Import_LastLineStillBeingWritten_ReadOnceComplete()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var partial = Line(t, 2);
        var file = Source("ALL.TXT", Line(t, 1) + "\n" + partial[..20]);
        Run(file).Imported.Should().Be(1);
        File.AppendAllText(file, partial[20..] + "\n");

        Run(file).Imported.Should().Be(1);

        JournalLines().Should().Equal(Line(t, 1), partial);
    }

    [Fact]
    public void Import_FileErasedAndStartedAgain_NewLinesRead()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var file = Source("ALL.TXT", Line(t, 1) + "\n" + Line(t, 2) + "\n" + Line(t, 3) + "\n");
        Run(file);
        File.WriteAllText(file, Line(t.AddDays(1), 9) + "\n");

        Run(file).Imported.Should().Be(1);

        JournalLines().Should().HaveCount(4);
    }

    [Fact]
    public void Import_FileErasedToSameStartButShorter_StartsAgain()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var file = Source("ALL.TXT", Line(t, 1) + "\n" + Line(t, 2) + "\n");
        Run(file);
        File.WriteAllText(file, Line(t, 1)[..10]);

        var r = Run(file);

        r.Imported.Should().Be(0);
        r.Completed.Should().BeTrue();
    }

    [Fact]
    public void Import_Stopped_CarriesOnWithoutGapsOrRepeats()
    {
        var t = new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var count = AllTxtImporter.BatchLines * 2 + 123;
        var sb = new StringBuilder();
        for (var i = 0; i < count; i++) sb.Append(Line(t.AddSeconds(15 * i), i)).Append('\n');
        var file = Source("ALL.TXT", sb.ToString());
        using var cts = new CancellationTokenSource();
        var reports = new List<WsjtxImportProgress>();
        var progress = new SyncProgress(p =>
        {
            reports.Add(p);
            if (p.Done > 0) cts.Cancel();
        });

        var first = new AllTxtImporter(Journal).Import([file], progress, cts.Token);

        first.Completed.Should().BeFalse();
        first.Imported.Should().Be(AllTxtImporter.BatchLines);
        reports.Should().NotBeEmpty();
        reports[^1].Done.Should().BeGreaterThan(0).And.BeLessThan(reports[^1].Total);
        var second = Run(file);
        second.Completed.Should().BeTrue();
        (first.Imported + second.Imported).Should().Be(count);
        var lines = JournalLines();
        lines.Should().HaveCount(count).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void Import_InterruptedAfterWritingBeforeSaving_ExtraLinesUndone()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var file = Source("ALL.TXT", Line(t, 1) + "\n");
        Run(file);
        // As if a run had appended lines and then stopped before saving its progress.
        File.AppendAllText(Path.Combine(Journal, "decodes-2025-06-wsjtx.txt"), Line(t, 2) + "\n");
        File.WriteAllText(Path.Combine(Journal, "decodes-2025-07-wsjtx.txt"), Line(t.AddMonths(1), 3) + "\n");
        File.AppendAllText(file, Line(t, 2) + "\n");

        Run(file).Imported.Should().Be(1);

        JournalLines().Should().Equal(Line(t, 1), Line(t, 2));
    }

    [Fact]
    public void Import_DamagedProgressFile_StartsAgainWithoutRepeats()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var file = Source("ALL.TXT", Line(t, 1) + "\n" + Line(t, 2) + "\n");
        var importer = new AllTxtImporter(Journal);
        Run(file);
        File.WriteAllText(importer.StatePath, "{ not json");

        Run(file).Imported.Should().Be(2);

        JournalLines().Should().HaveCount(2);
    }

    [Fact]
    public void Import_CostasOwnJournal_LeftAlone()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        Directory.CreateDirectory(Journal);
        var own = Path.Combine(Journal, "decodes-2025-06.txt");
        File.WriteAllText(own, "own line\n");
        Run(Source("ALL.TXT", Line(t, 1) + "\n"));
        File.ReadAllText(own).Should().Be("own line\n");
    }

    [Fact]
    public void Import_SourceNotChanged()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var file = Source("ALL.TXT", Line(t, 1) + "\r\n" + Line(t, 2) + "\r\n");
        var before = File.ReadAllBytes(file);
        var stamp = File.GetLastWriteTimeUtc(file);
        Run(file).Imported.Should().Be(2);
        File.ReadAllBytes(file).Should().Equal(before);
        File.GetLastWriteTimeUtc(file).Should().Be(stamp);
        JournalLines().Should().Equal(Line(t, 1), Line(t, 2));
    }

    [Fact]
    public void Import_TwoFiles_ProgressEndsAtTotal()
    {
        var t = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var a = Source("2025-ALL.TXT", Line(t, 1) + "\n");
        var b = Source("ALL.TXT", Line(t, 2) + "\n" + Line(t, 3)[..5]);
        var reports = new List<WsjtxImportProgress>();

        new AllTxtImporter(Journal).Import([a, b], new SyncProgress(reports.Add), TestContext.Current.CancellationToken).Completed.Should().BeTrue();

        reports[0].Done.Should().Be(0);
        reports[^1].Done.Should().Be(reports[^1].Total);
        reports[^1].Fraction.Should().Be(1);
        reports.Select(r => r.Done).Should().BeInAscendingOrder();
    }

    [Fact]
    public void Import_MissingFile_Throws()
    {
        var act = () => Run(Path.Combine(Wsjtx, "nope.txt"));
        act.Should().Throw<IOException>();
    }

    [Fact]
    public void Import_PreCancelled_NothingDone()
    {
        var file = Source("ALL.TXT", Ft8 + "\n");
        var r = new AllTxtImporter(Journal).Import([file], null, new CancellationToken(true));
        r.Completed.Should().BeFalse();
        JournalLines().Should().BeEmpty();
    }

    [Fact]
    public void FilesIn_SplitFilesFirstThenAllTxt_WsprLeftOut()
    {
        foreach (var n in new[] { "ALL.TXT", "2025-ALL.TXT", "2024-12-ALL.TXT", "ALL_WSPR.TXT", "OLD-ALL.TXT", "notes.txt" }) Source(n, "");
        AllTxtImporter.FilesIn(Wsjtx).Select(Path.GetFileName).Should().Equal("2024-12-ALL.TXT", "2025-ALL.TXT", "ALL.TXT");
        AllTxtImporter.FilesIn(null).Should().BeEmpty();
        AllTxtImporter.FilesIn(Path.Combine(_dir, "none")).Should().BeEmpty();
    }

    [Theory]
    [InlineData("ALL.TXT", true)]
    [InlineData("all.txt", true)]
    [InlineData("2025-ALL.TXT", true)]
    [InlineData("2025-06-ALL.TXT", true)]
    [InlineData("2025-13-ALL.TXT", false)]
    [InlineData("ALL_WSPR.TXT", false)]
    [InlineData("X-ALL.TXT", false)]
    public void IsAllTxtName_OnlyWsjtxNames(string name, bool expected) => AllTxtImporter.IsAllTxtName(name).Should().Be(expected);

    private sealed class SyncProgress(Action<WsjtxImportProgress> report) : IProgress<WsjtxImportProgress>
    {
        public void Report(WsjtxImportProgress value) => report(value);
    }
}
