// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ft8Client.Core.History;
using Ft8Client.Data.Files;
using Ft8Client.Data.Settings;

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// Copies FT8, FT4 and FT2 lines from WSJT-X's <c>ALL.TXT</c> files into the decode journal, where receive history (When to
/// look, the Awards view) reads them. WSJT-X writes the same layout as the journal (docs/08-open-questions.md), so lines
/// are copied as they are, into their own month files (<c>decodes-2025-06-wsjtx.txt</c>) beside Costas's own. Lines in
/// any other layout are counted and left out, never guessed at. Files are streamed, so a file of a gigabyte or more
/// takes memory for one batch only. Progress is saved after every batch: a stopped import carries on where it left off,
/// and importing again later reads only what WSJT-X has added since. WSJT-X's files are opened for reading only.
/// </summary>
public sealed class AllTxtImporter
{
    /// <summary>The file the import's progress is kept in, in the journal folder.</summary>
    public const string StateFileName = "wsjtx-import.json";

    /// <summary>The end of the name of every journal file the import writes.</summary>
    public const string OutputSuffix = "-wsjtx.txt";

    /// <summary>Lines written to the journal per batch (and between saves of the progress).</summary>
    public const int BatchLines = 20_000;

    private const int FingerprintBytes = 512;
    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly JsonSerializerOptions Json = new(SettingsStore.Json) { WriteIndented = true };

    private readonly string _journalFolder;

    /// <summary>Creates an importer that writes into <paramref name="journalFolder"/>.</summary>
    public AllTxtImporter(string journalFolder) => _journalFolder = journalFolder;

    /// <summary>The progress file.</summary>
    public string StatePath => Path.Combine(_journalFolder, StateFileName);

    /// <summary>
    /// The <c>ALL.TXT</c> files in a WSJT-X data folder: <c>ALL.TXT</c> and the yearly and monthly files WSJT-X writes
    /// when asked to split it (<c>2025-ALL.TXT</c>, <c>2025-06-ALL.TXT</c>), oldest first. <c>ALL_WSPR.TXT</c> is not
    /// one of them. Empty when the folder is missing or cannot be read.
    /// </summary>
    public static IReadOnlyList<string> FilesIn(string? dataFolder)
    {
        if (dataFolder is null) return [];
        try
        {
            return Directory.GetFiles(dataFolder, "*ALL.TXT")
                .Where(f => IsAllTxtName(Path.GetFileName(f)))
                // Split files first, by date, then ALL.TXT, which holds whatever was written before or after splitting.
                .OrderBy(f => Path.GetFileName(f).Equals("ALL.TXT", StringComparison.OrdinalIgnoreCase))
                .ThenBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>True for <c>ALL.TXT</c>, <c>yyyy-ALL.TXT</c> and <c>yyyy-MM-ALL.TXT</c>.</summary>
    public static bool IsAllTxtName(string name)
    {
        if (name.Equals("ALL.TXT", StringComparison.OrdinalIgnoreCase)) return true;
        if (!name.EndsWith("-ALL.TXT", StringComparison.OrdinalIgnoreCase)) return false;
        var date = name[..^"-ALL.TXT".Length];
        return DateTime.TryParseExact(date, ["yyyy", "yyyy-MM"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    /// <summary>
    /// Imports <paramref name="files"/>, carrying on from the saved progress. Cancelling stops after the current batch
    /// with the progress saved, and returns a result that is not <see cref="AllTxtImportResult.Completed"/>. A file that
    /// cannot be read is an error (<see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>); the progress
    /// up to it is kept.
    /// </summary>
    public AllTxtImportResult Import(IReadOnlyList<string> files, IProgress<WsjtxImportProgress>? progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(files);
        Directory.CreateDirectory(_journalFolder);
        var state = LoadState();
        Rewind(state);
        var total = 0L;
        var done = 0L;
        var plans = new List<(string Path, AllTxtSourceState Source, long Length)>();
        foreach (var path in files)
        {
            var length = new FileInfo(path).Length;
            var source = Source(state, path, length);
            plans.Add((path, source, length));
            total += length;
            done += Math.Min(source.Offset, length);
        }
        progress?.Report(new WsjtxImportProgress(done, total));
        var results = new List<AllTxtFileResult>();
        foreach (var (path, source, length) in plans)
        {
            if (ct.IsCancellationRequested) return new AllTxtImportResult(results, false);
            var r = ImportFile(path, source, length, state, ref done, total, progress, ct);
            results.Add(r.Result);
            if (!r.Finished) return new AllTxtImportResult(results, false);
        }
        return new AllTxtImportResult(results, true);
    }

    private (AllTxtFileResult Result, bool Finished) ImportFile(string path, AllTxtSourceState source, long length, AllTxtImportState state,
        ref long done, long total, IProgress<WsjtxImportProgress>? progress, CancellationToken ct)
    {
        long imported = 0, other = 0, unknown = 0;
        var batch = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        var batchLines = 0;
        var start = Math.Min(source.Offset, length);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        stream.Position = start;
        var reader = new LineReader(stream);
        while (reader.Next(out var bytes))
        {
            var line = Utf8.GetString(bytes).TrimEnd('\r', ' ', '\t');
            if (line.Length > 0)
            {
                if (!JournalLine.TryParse(line, out var j)) unknown++;
                else if (j!.Mode is not ("FT8" or "FT4" or "FT2")) other++;
                else
                {
                    imported++;
                    var name = OutputName(j.Utc);
                    if (!batch.TryGetValue(name, out var sb)) batch[name] = sb = new StringBuilder();
                    sb.Append(line).Append('\n');
                    batchLines++;
                }
            }
            if (batchLines >= BatchLines || reader.LinesSinceMark >= BatchLines * 4)
            {
                Flush(batch, state, source, reader.Position);
                batchLines = 0;
                reader.Mark();
                progress?.Report(new WsjtxImportProgress(done + (reader.Position - start), total));
                if (ct.IsCancellationRequested)
                {
                    done += reader.Position - start;
                    return (new AllTxtFileResult(path, imported, other, unknown), false);
                }
            }
        }
        // A last line with no line end may still be being written; it is read next time.
        Flush(batch, state, source, reader.Position);
        done += length - start;
        progress?.Report(new WsjtxImportProgress(done, total));
        return (new AllTxtFileResult(path, imported, other, unknown), true);
    }

    // Appends the batch to the journal, then saves how far the source has been read and how long each journal file is,
    // so a crash between the two is undone by Rewind rather than leaving lines in twice.
    private void Flush(Dictionary<string, StringBuilder> batch, AllTxtImportState state, AllTxtSourceState source, long position)
    {
        foreach (var (name, sb) in batch)
        {
            var path = Path.Combine(_journalFolder, name);
            File.AppendAllText(path, sb.ToString(), Utf8);
            state.Outputs[name] = new FileInfo(path).Length;
        }
        batch.Clear();
        source.Offset = position;
        AtomicFile.WriteAllText(StatePath, JsonSerializer.Serialize(state, Json));
    }

    // Cuts each journal file this import writes back to the length saved with the progress, and empties any the saved
    // progress does not know: lines written after the last save are read again from the source.
    private void Rewind(AllTxtImportState state)
    {
        foreach (var path in Directory.GetFiles(_journalFolder, "decodes-*" + OutputSuffix))
        {
            var name = Path.GetFileName(path);
            var keep = state.Outputs.GetValueOrDefault(name);
            var length = new FileInfo(path).Length;
            if (length <= keep) continue;
            using var f = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
            f.SetLength(keep);
        }
    }

    private AllTxtImportState LoadState()
    {
        try
        {
            if (File.Exists(StatePath)) return JsonSerializer.Deserialize<AllTxtImportState>(File.ReadAllText(StatePath), Json) ?? new();
        }
        catch (JsonException)
        {
            // A damaged progress file: start again, and Rewind empties what the import wrote before.
        }
        return new AllTxtImportState();
    }

    // The saved progress for a file, or a fresh start when the file is new, shorter than what was read, or begins
    // differently (WSJT-X's "Erase ALL.TXT", then new lines).
    private static AllTxtSourceState Source(AllTxtImportState state, string path, long length)
    {
        var full = Path.GetFullPath(path);
        var s = state.Sources.FirstOrDefault(x => string.Equals(x.Path, full, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        if (s is null)
        {
            s = new AllTxtSourceState { Path = full };
            state.Sources.Add(s);
        }
        var head = Head(path, s.FingerprintLength > 0 ? s.FingerprintLength : FingerprintBytes);
        if (s.Offset > length || (s.FingerprintLength > 0 && (head.Length < s.FingerprintLength || Hash(head) != s.Fingerprint))) s.Offset = 0;
        if (s.Offset == 0 || s.FingerprintLength < FingerprintBytes)
        {
            var newHead = Head(path, FingerprintBytes);
            s.FingerprintLength = newHead.Length;
            s.Fingerprint = Hash(newHead);
        }
        return s;
    }

    private static byte[] Head(string path, int count)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[Math.Min(count, f.Length)];
        f.ReadExactly(buffer);
        return buffer;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>The journal file a line from <paramref name="utc"/> goes in.</summary>
    public static string OutputName(DateTime utc) => string.Create(CultureInfo.InvariantCulture, $"decodes-{utc:yyyy-MM}{OutputSuffix}");
}
