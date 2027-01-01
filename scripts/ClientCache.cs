#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB.Paged/ReactiveDB.Paged.csproj
#:property TreatWarningsAsErrors=true
#:property PublishAot=true
#:include ../benchmarks/ReactiveDB.Benchmarks/EndToEnd/ClientCacheRows.cs
#:include ../src/ReactiveDB/JournalRecoveryWork.cs

using System.Buffers;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ReactiveDB;
using ReactiveDB.Paged;
using static ReactiveDB.Benchmarks.EndToEnd.ClientCacheRows;

namespace ReactiveDB.Benchmarks;

/// <summary>Native AOT file-cache benchmark.</summary>
internal static class ClientCache
{
    /// <summary>Number of synthetic names.</summary>
    private const int Entries = 180_000;

    /// <summary>Maximum names per page.</summary>
    private const int PageSize = 4096;

    /// <summary>Repeated directory count.</summary>
    private const int Directories = 32;

    /// <summary>Number of full-width records.</summary>
    private const int LongNames = 142_736;

    /// <summary>Maximum name width without delimiter.</summary>
    private const int Width = 46;

    /// <summary>Second generation and pair size.</summary>
    private const int Second = 2;

    /// <summary>Checkpoint metric offset.</summary>
    private const int CheckpointTime = 3;

    /// <summary>Reopen metric offset.</summary>
    private const int OpenTime = 6;

    /// <summary>Validated read metric offset.</summary>
    private const int VerifiedTime = 8;

    /// <summary>Key range reserved for a page.</summary>
    private const int Stride = 1024;

    /// <summary>Reported upper quantile.</summary>
    private const double Tail = 0.95;

    /// <summary>Measured rounds after warmup.</summary>
    private const int Samples = 21;

    /// <summary>Number of untimed priming rounds.</summary>
    private const int KeyedWarmups = 3;

    /// <summary>Paired opens per layout comparison.</summary>
    private const int LayoutPairs = 201;

    /// <summary>Commits after the checkpoint in the longest layout comparison.</summary>
    private const int JournalCommits = 8;

    /// <summary>Page count for the keyed corpus.</summary>
    private const int LookupPages = 64;

    /// <summary>Name count per keyed page.</summary>
    private const int NamesPerPage = 2048;

    /// <summary>Maximum width of a keyed name before its delimiter.</summary>
    private const int LookupWidth = 67;

    /// <summary>Cache budget for the append-only keyed comparison.</summary>
    private const int KeyedBudget = 1024 * 1024;

    /// <summary>Append-only layout label.</summary>
    private const string PagedLayout = "paged";

    /// <summary>Allocated checkpoint layout label.</summary>
    private const string Format3Layout = "format3";

    /// <summary>SQL binary column name.</summary>
    private const string Payload = "payload";

    /// <summary>Parser diagnostic label.</summary>
    private const string ParseMode = "parse";

    /// <summary>Label for Brotli pages.</summary>
    private const string CompressedForm = "compressed";

    /// <summary>Changed page ordinal.</summary>
    private const int Middle = 22;

    /// <summary>Synthetic root identifier.</summary>
    private const string Root = "root-1";

    /// <summary>Key and payload columns.</summary>
    private const int Columns = 63;

    /// <summary>Payload bytes per binary row.</summary>
    private const int Chunk = (Columns - 1) * sizeof(long);

    /// <summary>Uncancelled benchmark token.</summary>
    private static readonly CancellationToken Token = CancellationToken.None;

    /// <summary>Bound BLOB upsert template.</summary>
    private static readonly SqlParameterTemplate Insert = SqlParameters.Prepare("INSERT OR REPLACE INTO chunks VALUES ('root-1', ?, ?)");

    /// <summary>Seed corpus.</summary>
    private static readonly byte[][] Original = CreatePages();

    /// <summary>Runs rotating paired trials and prints nearest-rank statistics.</summary>
    /// <param name="args">Optional diagnostic mode and path, or keyed mode and fixture directory.</param>
    /// <returns>Operation completion.</returns>
    private static Task Main(string[] args) => args switch
    {
        [] => RunTrialsAsync(),
        ["keyed"] => RunKeyedAsync(),
        ["layouts"] => RunLayoutsAsync(),
        ["keyed", var directory] => RunKeyedAsync(directory),
        ["keyed-format3", var directory] => RunKeyedAsync(directory, format3Only: true),
        _ => DiagnoseAsync(args),
    };

    /// <summary>Measures open, one keyed read, all keyed reads and client decoding.</summary>
    /// <param name="fixturePath">Optional directory for keeping fixtures across executable versions.</param>
    /// <param name="format3Only">Limits a paired comparison to format 3.</param>
    /// <returns>Benchmark completion.</returns>
    private static async Task RunKeyedAsync(string? fixturePath = null, bool format3Only = false)
    {
        var raw = CreateKeyedPages();
        var compressed = Array.ConvertAll(raw, Compress);
        var directory = Directory.CreateDirectory(fixturePath ?? Path.Combine(Environment.CurrentDirectory, $"cache-{Guid.NewGuid():N}"));
        try
        {
            await Console.Out.WriteLineAsync($"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; "
                + $"{Environment.ProcessorCount} logical CPUs; server GC={System.Runtime.GCSettings.IsServerGC}");
            await Console.Out.WriteLineAsync($"payload bytes: raw={TotalBytes(raw)}, compressed={TotalBytes(compressed)}");
            await Console.Out.WriteLineAsync("form,layout,file_bytes,operation,allocated_p50,allocated_p95,retained_bytes,ms_p50,ms_p95");
            string[] layouts = format3Only ? [Format3Layout] : ["typed", Format3Layout, "sql", PagedLayout];
            foreach (var (form, data) in new[] { ("raw", raw), (CompressedForm, compressed) })
            {
                foreach (var layout in layouts)
                {
                    var path = Path.Combine(directory.FullName, $"{form}-{layout}.dbrx");
                    if (!File.Exists(path))
                    {
                        await SeedKeyedAsync(path, layout, data);
                    }

                    await MeasureKeyedAsync(path, form, layout, data);
                    if (layout == "typed")
                    {
                        await MeasureLegacyStagesAsync(path, form);
                    }
                }

                if (format3Only)
                {
                    continue;
                }

                if (form == CompressedForm)
                {
                    await MeasureClientAsync(form, "decompress-all", () => Inflate(data, raw));
                }

                await MeasureClientAsync(form, "decode-all", () => DecodeNames(raw));
            }
        }
        finally
        {
            if (fixturePath is null)
            {
                directory.Delete(recursive: true);
            }
        }
    }

    /// <summary>Compares opens of one row with 64 page rows for the same data and codec.</summary>
    /// <returns>Benchmark completion.</returns>
    private static async Task RunLayoutsAsync()
    {
        var raw = CreateKeyedPages();
        var compressed = Array.ConvertAll(raw, Compress);
        var directory = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, $"cache-{Guid.NewGuid():N}"));
        try
        {
            await Console.Out.WriteLineAsync($"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; {Environment.ProcessorCount} logical CPUs");
            await Console.Out.WriteLineAsync("form,journal,stage,one_ms_p50,rows_ms_p50,pair_diff_ms_p50,pair_diff_ci95_low,pair_diff_ci95_high,one_bytes_p50,rows_bytes_p50");
            foreach (var (form, data) in new[] { ("raw", raw), (CompressedForm, compressed) })
            {
                foreach (var journal in new[] { 0, 1, JournalCommits })
                {
                    var one = Path.Combine(directory.FullName, $"{form}-{journal}-one.dbrx");
                    var rows = Path.Combine(directory.FullName, $"{form}-{journal}-rows.dbrx");
                    await SeedLayoutAsync(one, data, true, journal);
                    await SeedLayoutAsync(rows, data, false, journal);
                    await CompareAsync($"{form},{journal},open", () => OpenLayoutAsync(one, data, true), () => OpenLayoutAsync(rows, data, false));
                    if (journal == 0)
                    {
                        await CompareAsync($"{form},{journal},row-codec", () => DecodeLayoutAsync(one, true), () => DecodeLayoutAsync(rows, false));
                    }
                }
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Compresses one page.</summary>
    /// <param name="bytes">Raw page.</param>
    /// <returns>Brotli data.</returns>
    private static byte[] Compress(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var encoder = new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            encoder.Write(bytes);
        }

        return output.ToArray();
    }

    /// <summary>Writes a checkpoint and then commits that replace one page.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="data">Pages.</param>
    /// <param name="single">Whether one row holds all pages.</param>
    /// <param name="journal">Commits after the checkpoint.</param>
    /// <returns>Seed completion.</returns>
    private static async Task SeedLayoutAsync(string path, byte[][] data, bool single, int journal)
    {
        await using var file = await DatabaseFile.OpenAsync(path, Schema, Token);
        for (var commit = 0; commit <= journal; commit++)
        {
            var version = commit;
            _ = await file.WriteAsync(
                async (tx, ct) =>
                {
                    if (single)
                    {
                        _ = await (version == 0 ? tx.Create(Bundles) : tx.Open(Bundles)).UpsertAsync([new(Root, version, data)], ct);
                        return;
                    }

                    var pages = new Page[version == 0 ? data.Length : 1];
                    for (var i = 0; i < pages.Length; i++)
                    {
                        var number = version == 0 ? i : Middle;
                        pages[i] = new(Root, number, data[number]);
                    }

                    _ = await (version == 0 ? tx.Create(Pages) : tx.Open(Pages)).UpsertAsync(pages, ct);
                    _ = await (version == 0 ? tx.Create(Headers) : tx.Open(Headers)).UpsertAsync([new(Root, version, data.Length)], ct);
                },
                Token);
        }
    }

    /// <summary>Opens a database and verifies the pages after stopping the clock.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="data">Expected pages.</param>
    /// <param name="single">Whether one row holds all pages.</param>
    /// <returns>Bytes and time of the open.</returns>
    private static async Task<(long Bytes, double Ms)> OpenLayoutAsync(string path, byte[][] data, bool single)
    {
        var start = Start();
        await using var file = await DatabaseFile.OpenAsync(path, Schema, Token);
        var observed = Observe(start);
        for (var i = 0; i < data.Length; i++)
        {
            CheckBytes(single ? file.Current.Open(Bundles).Current.Rows[Root].Pages[i] : file.Current.Open(Pages).Current.Rows[(Root, i)].Bytes, data[i]);
        }

        return observed;
    }

    /// <summary>Measures only the generated row codec on a parsed checkpoint.</summary>
    /// <param name="path">Database file without a journal.</param>
    /// <param name="single">Whether one row holds all pages.</param>
    /// <returns>Bytes and time of decoding.</returns>
    private static async Task<(long Bytes, double Ms)> DecodeLayoutAsync(string path, bool single)
    {
        var file = await File.ReadAllBytesAsync(path, Token);
        using var document = await JournalRecoveryWork.ParseAsync(file.AsMemory(SHA256.HashSizeInBytes), Token);
        var data = ReadPageElement(document.RootElement, single ? "bundles" : "pages");
        var start = Start();
        object? rows = single ? data.Deserialize(CacheJson.Default.BundleArray) : data.Deserialize(CacheJson.Default.PageArray);
        var observed = Observe(start);
        GC.KeepAlive(rows);
        return observed;
    }

    /// <summary>Alternates both variants and reports the median paired difference with its 95% confidence interval.</summary>
    /// <param name="label">CSV label.</param>
    /// <param name="one">One-row variant.</param>
    /// <param name="rows">Page-row variant.</param>
    /// <returns>Output completion.</returns>
    private static async Task CompareAsync(string label, Func<Task<(long Bytes, double Ms)>> one, Func<Task<(long Bytes, double Ms)>> rows)
    {
        const double normalQuantile = 1.96;
        var results = new (double One, double Rows, double Difference, long OneBytes, long RowsBytes)[LayoutPairs];
        for (var run = -KeyedWarmups; run < results.Length; run++)
        {
            // Alternate the order so that neither variant always follows the other's garbage.
            var first = run % Second == 0;
            var a = first ? await one() : default;
            var b = await rows();
            if (!first)
            {
                a = await one();
            }

            if (run >= 0)
            {
                results[run] = (a.Ms, b.Ms, b.Ms - a.Ms, a.Bytes, b.Bytes);
            }
        }

        // Order statistics give a confidence interval of the median without assuming a distribution.
        var margin = normalQuantile * Math.Sqrt(LayoutPairs) / Second;
        const int middle = LayoutPairs / Second;
        var differences = Sorted(static row => row.Difference);
        var low = differences[(int)Math.Floor(middle - margin)];
        var high = differences[(int)Math.Ceiling(middle + margin)];
        var oneMs = Sorted(static row => row.One)[middle];
        var rowsMs = Sorted(static row => row.Rows)[middle];
        var oneBytes = Sorted(static row => row.OneBytes)[middle];
        var rowsBytes = Sorted(static row => row.RowsBytes)[middle];
        await Console.Out.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"{label},{oneMs:F3},{rowsMs:F3},{differences[middle]:F3},{low:F3},{high:F3},{oneBytes:F0},{rowsBytes:F0}"));

        double[] Sorted(Func<(double One, double Rows, double Difference, long OneBytes, long RowsBytes), double> select)
        {
            var values = Array.ConvertAll(results, row => select(row));
            Array.Sort(values);
            return values;
        }
    }

    /// <summary>Builds deterministic NUL-delimited UTF-8 filename pages.</summary>
    /// <returns>The raw corpus.</returns>
    private static byte[][] CreateKeyedPages()
    {
        const int ShortNameInterval = 4;
        const ulong Nibble = 0xF;
        var raw = new byte[LookupPages][];
        ulong state = 0x7b231535;
        for (var page = 0; page < raw.Length; page++)
        {
            var names = new StringBuilder();
            for (var number = 0; number < NamesPerPage; number++)
            {
                var ordinal = (page * NamesPerPage) + number;
                var low = NextNameBits(ref state) & Nibble;
                var high = NextNameBits(ref state);
                var name = string.Create(CultureInfo.InvariantCulture, $"docs/Department{ordinal % Directories:D2}/Archive/Entry{ordinal:D6}_{high:x16}{low:x1}.txt");
                _ = names.Append(name.PadRight(ordinal % ShortNameInterval == 0 ? LookupWidth - Second : LookupWidth, '_')).Append('\0');
            }

            raw[page] = Encoding.UTF8.GetBytes(names.ToString());
        }

        return raw;
    }

    /// <summary>Advances the synthetic corpus generator.</summary>
    /// <param name="state">Current generator state.</param>
    /// <returns>The next bits.</returns>
    private static ulong NextNameBits(ref ulong state)
    {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        return state;
    }

    /// <summary>Writes one generation using the selected checkpoint or append-only layout.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="layout">Storage layout.</param>
    /// <param name="pages">Expected payloads.</param>
    /// <returns>Seed completion.</returns>
    private static async Task SeedKeyedAsync(string path, string layout, byte[][] pages)
    {
        if (layout == PagedLayout)
        {
            await using var store = await PagedDatabase.OpenAsync(path, Columns, KeyedBudget, Token);
            await store.AppendAsync(Pack(pages, true, 0).ToAsyncEnumerable(), Token);
            return;
        }

        await using var file = await DatabaseFile.OpenAsync(path, Schema, Token);
        await CommitAsync(file, pages, true, layout == "sql" ? "sql" : "page", true);
        if (layout == Format3Layout)
        {
            await file.CheckpointFormat3Async(Token);
        }
        else
        {
            await file.CheckpointAsync(Token);
        }
    }

    /// <summary>Samples a fresh open followed by single-page and full keyed reads.</summary>
    /// <param name="path">Seeded database.</param>
    /// <param name="form">Payload representation.</param>
    /// <param name="layout">Storage layout.</param>
    /// <param name="data">Expected pages.</param>
    /// <returns>Measurement completion.</returns>
    private static async Task MeasureKeyedAsync(string path, string form, string layout, byte[][] data)
    {
        string[] operations = ["open", "one", "all"];
        var results = Array.ConvertAll(operations, static _ => new (long Bytes, double Ms)[Samples]);
        var retained = new long[operations.Length];
        var statement = SqlParameters.Prepare("SELECT payload FROM chunks WHERE r = 'root-1' AND n = ?");
        var queries = new BoundSqlParameters[data.Length];
        for (var i = 0; i < queries.Length; i++)
        {
            queries[i] = statement.Bind(i);
        }

        var packed = Array.ConvertAll(data, static page => new byte[page.Length]);
        var sql = new Blob[data.Length];
        var typed = new byte[data.Length][];
        for (var run = -KeyedWarmups; run <= Samples; run++)
        {
            // Heap snapshots run separately from timing and allocation samples.
            var heap = run == Samples;
            var before = heap ? GC.GetTotalMemory(true) : 0;
            var start = Start();
            if (layout == PagedLayout)
            {
                await using var file = await PagedDatabase.OpenAsync(path, Columns, KeyedBudget, Token);
                Capture(0, start);
                var snapshot = file.Current;
                await MeasureReadsAsync(data.Length, Capture, i => ReadChunksAsync(snapshot, i, packed[i]), i => CheckBytes(packed[i], data[i]));
            }
            else
            {
                await using var file = await DatabaseFile.OpenAsync(path, Schema, Token);
                Capture(0, start);
                await MeasureCatalogReadsAsync(file.Current, layout, data, queries, sql, typed, Capture);
            }

            void Capture(int operation, (long Bytes, long Time) began)
            {
                if (heap)
                {
                    var live = GC.GetTotalMemory(true);
                    retained[operation] = live - before;
                    before = live;
                }
                else if (run >= 0)
                {
                    results[operation][run] = Observe(began);
                }
            }
        }

        var length = new FileInfo(path).Length;
        for (var operation = 0; operation < operations.Length; operation++)
        {
            await PrintKeyedAsync($"{form},{layout},{length},{operations[operation]}", retained[operation], results[operation]);
        }
    }

    /// <summary>Measures reads from a typed or SQL catalog snapshot.</summary>
    /// <param name="snapshot">Pinned catalog.</param>
    /// <param name="layout">Storage layout.</param>
    /// <param name="data">Expected pages.</param>
    /// <param name="queries">Prebound keyed SQL statements.</param>
    /// <param name="sql">Result slots for SQL reads.</param>
    /// <param name="typed">Result slots for typed reads.</param>
    /// <param name="capture">Captures timing or retained bytes.</param>
    /// <returns>Measurement completion.</returns>
    private static ValueTask MeasureCatalogReadsAsync(
        DatabaseSnapshot snapshot,
        string layout,
        byte[][] data,
        BoundSqlParameters[] queries,
        Blob[] sql,
        byte[][] typed,
        Action<int, (long Bytes, long Time)> capture)
    {
        if (layout == "sql")
        {
            return MeasureReadsAsync(
                data.Length,
                capture,
                async i => sql[i] = await ReadSqlAsync(snapshot, queries[i]),
                i =>
                {
                    CheckBytes(sql[i].Bytes, data[i]);
                    sql[i] = null!;
                });
        }

        var rows = snapshot.Open(Pages).Current.Rows;
        return MeasureReadsAsync(
            data.Length,
            capture,
            i =>
            {
                typed[i] = rows[(Root, i)].Bytes;
                return ValueTask.CompletedTask;
            },
            i =>
            {
                CheckBytes(typed[i], data[i]);
                typed[i] = null!;
            });
    }

    /// <summary>Measures keyed reads and verifies payloads after stopping the clock.</summary>
    /// <param name="count">Number of pages.</param>
    /// <param name="capture">Captures timing or retained bytes.</param>
    /// <param name="read">Keyed read operation.</param>
    /// <param name="verify">Untimed result check.</param>
    /// <returns>Read completion.</returns>
    private static async ValueTask MeasureReadsAsync(int count, Action<int, (long Bytes, long Time)> capture, Func<int, ValueTask> read, Action<int> verify)
    {
        var start = Start();
        await read(Middle);
        capture(1, start);
        verify(Middle);
        start = Start();
        for (var i = 0; i < count; i++)
        {
            await read(i);
        }

        capture(Second, start);
        for (var i = 0; i < count; i++)
        {
            verify(i);
        }
    }

    /// <summary>Executes one prepared primary-key query.</summary>
    /// <param name="snapshot">Pinned SQL catalog.</param>
    /// <param name="query">Bound page query.</param>
    /// <returns>The immutable page value.</returns>
    /// <exception cref="InvalidDataException">The query misses or returns more than one page.</exception>
    private static async ValueTask<Blob> ReadSqlAsync(DatabaseSnapshot snapshot, BoundSqlParameters query)
    {
        Blob? page = null;
        await foreach (var row in query.Query(snapshot, Token))
        {
            if (page is not null)
            {
                throw new InvalidDataException("Expected only one SQL page.");
            }

            page = (Blob)row[Payload]!;
        }

        return page ?? throw new InvalidDataException("Missing SQL page.");
    }

    /// <summary>Seeks the chunk keys and reconstructs one page in caller storage.</summary>
    /// <param name="snapshot">Pinned column store.</param>
    /// <param name="number">Page number.</param>
    /// <param name="destination">Exact-size caller buffer.</param>
    /// <returns>Read completion.</returns>
    /// <exception cref="InvalidDataException">A chunk key is missing.</exception>
    private static async ValueTask ReadChunksAsync(PagedSnapshot snapshot, int number, byte[] destination)
    {
        for (var offset = 0; offset < destination.Length; offset += Chunk)
        {
            var row = await snapshot.FindAsync((number * Stride) + (offset / Chunk), Token)
                ?? throw new InvalidDataException("Missing binary chunk.");
            var length = Math.Min(Chunk, destination.Length - offset);
            MemoryMarshal.AsBytes(row.AsSpan(1))[..length].CopyTo(destination.AsSpan(offset));
        }
    }

    /// <summary>Checks one complete payload.</summary>
    /// <param name="actual">Read bytes.</param>
    /// <param name="expected">Seed bytes.</param>
    /// <exception cref="InvalidDataException">The read differs from the seed.</exception>
    private static void CheckBytes(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected)
    {
        if (!actual.SequenceEqual(expected))
        {
            throw new InvalidDataException("Unexpected page payload.");
        }
    }

    /// <summary>Measures a client operation independently of engine reads.</summary>
    /// <param name="form">Payload representation.</param>
    /// <param name="operation">Operation label.</param>
    /// <param name="action">Returns the client-owned result.</param>
    /// <returns>Report completion.</returns>
    private static Task MeasureClientAsync(string form, string operation, Func<Array> action)
    {
        var results = new (long Bytes, double Ms)[Samples];
        for (var run = -KeyedWarmups; run < Samples; run++)
        {
            var start = Start();
            var value = action();
            var observed = Observe(start);
            GC.KeepAlive(value);
            if (run >= 0)
            {
                results[run] = observed;
            }
        }

        var before = GC.GetTotalMemory(true);
        var live = action();
        var retained = GC.GetTotalMemory(true) - before;
        GC.KeepAlive(live);
        return PrintKeyedAsync($"{form},client,,{operation}", retained, results);
    }

    /// <summary>Decompresses independently stored Brotli pages into new exact-size arrays.</summary>
    /// <param name="stored">Compressed input.</param>
    /// <param name="raw">Source page lengths.</param>
    /// <returns>Application-owned pages.</returns>
    /// <exception cref="InvalidDataException">Compressed data does not produce the expected size.</exception>
    private static byte[][] Inflate(byte[][] stored, byte[][] raw)
    {
        var pages = new byte[stored.Length][];
        for (var i = 0; i < stored.Length; i++)
        {
            var bytes = new byte[raw[i].Length];
            if (!BrotliDecoder.TryDecompress(stored[i], bytes, out var written) || written != bytes.Length)
            {
                throw new InvalidDataException("Unexpected decompressed size.");
            }

            pages[i] = bytes;
        }

        return pages;
    }

    /// <summary>Decodes the NUL-delimited UTF-8 corpus into a retained string array.</summary>
    /// <param name="raw">Uncompressed pages.</param>
    /// <returns>Filename strings in page order.</returns>
    private static string[] DecodeNames(byte[][] raw)
    {
        var names = new string[LookupPages * NamesPerPage];
        var index = 0;
        foreach (var page in raw)
        {
            var remaining = page.AsSpan();
            while (!remaining.IsEmpty)
            {
                var end = remaining.IndexOf((byte)0);
                names[index] = Encoding.UTF8.GetString(remaining[..end]);
                index++;
                remaining = remaining[(end + 1)..];
            }
        }

        return names;
    }

    /// <summary>Isolates the major legacy recovery stages on a typed checkpoint.</summary>
    /// <param name="path">Seeded checkpoint.</param>
    /// <param name="form">Payload representation.</param>
    /// <returns>Measurement completion.</returns>
    /// <exception cref="InvalidDataException">The checkpoint lacks typed pages.</exception>
    private static async Task MeasureLegacyStagesAsync(string path, string form)
    {
        string[] stages = ["file-read", "hash", ParseMode, "row-codec", "page-index", "base64"];
        var results = Array.ConvertAll(stages, static _ => new (long Bytes, double Ms)[Samples]);
        for (var run = -KeyedWarmups; run < Samples; run++)
        {
            var start = Start();
            var file = await File.ReadAllBytesAsync(path, Token);
            var input = Observe(start);
            var payload = file.AsMemory(SHA256.HashSizeInBytes);
            start = Start();
            var digest = await JournalRecoveryWork.HashAsync(payload, Token);
            var hash = Observe(start);
            CheckBytes(digest, file.AsSpan(0, SHA256.HashSizeInBytes));
            start = Start();
            using var document = await JournalRecoveryWork.ParseAsync(payload, Token);
            var parse = Observe(start);
            var data = ReadPageElement(document.RootElement, "pages");
            start = Start();
            var rows = data.Deserialize(CacheJson.Default.PageArray) ?? throw new InvalidDataException("Missing typed pages.");
            var codec = Observe(start);
            start = Start();
            var index = ImmutableDictionary.CreateBuilder<(string Root, int Number), Page>();
            foreach (var row in rows)
            {
                _ = index.TryAdd((row.Root, row.Number), row);
            }

            GC.KeepAlive(index.ToImmutable());
            var indexed = Observe(start);
            start = Start();
            foreach (var row in data.EnumerateArray())
            {
                GC.KeepAlive(row.GetProperty("Bytes").GetBytesFromBase64());
            }

            var base64 = Observe(start);
            if (run < 0)
            {
                continue;
            }

            (results[0][run], results[1][run], results[2][run], results[3][run], results[4][run], results[5][run]) =
                (input, hash, parse, codec, indexed, base64);
        }

        for (var stage = 0; stage < stages.Length; stage++)
        {
            await PrintKeyedAsync($"{form},legacy-stage,,{stages[stage]}", null, results[stage]);
        }
    }

    /// <summary>Finds the typed page array in a legacy checkpoint.</summary>
    /// <param name="root">Checkpoint JSON.</param>
    /// <param name="table">Stored table name.</param>
    /// <returns>Typed row data.</returns>
    /// <exception cref="InvalidDataException">The typed page table is missing.</exception>
    private static JsonElement ReadPageElement(JsonElement root, string table)
    {
        foreach (var entry in root.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.Array && entry[0].ValueEquals(table))
            {
                return entry[Second];
            }
        }

        throw new InvalidDataException("Missing page table.");
    }

    /// <summary>Captures an operation's process allocation and wall time.</summary>
    /// <param name="start">Operation baselines.</param>
    /// <returns>Bytes allocated and elapsed milliseconds.</returns>
    private static (long Bytes, double Ms) Observe((long Bytes, long Time) start) =>
        (GC.GetTotalAllocatedBytes(true) - start.Bytes, Stopwatch.GetElapsedTime(start.Time).TotalMilliseconds);

    /// <summary>Prints median and nearest-rank p95 for each measurement.</summary>
    /// <param name="label">CSV operation label.</param>
    /// <param name="retained">Separate live-heap estimate, if measured.</param>
    /// <param name="observations">Measured runs.</param>
    /// <returns>Output completion.</returns>
    private static Task PrintKeyedAsync(string label, long? retained, (long Bytes, double Ms)[] observations)
    {
        var bytes = Array.ConvertAll(observations, static value => value.Bytes);
        var times = Array.ConvertAll(observations, static value => value.Ms);
        Array.Sort(bytes);
        Array.Sort(times);
        const int Median = Samples / Second;
        var p95 = (int)Math.Ceiling(Samples * Tail) - 1;
        return Console.Out.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{label},{bytes[Median]},{bytes[p95]},{retained},{times[Median]:F6},{times[p95]:F6}"));
    }

    /// <summary>Compare all update layouts.</summary>
    /// <returns>Trial completion.</returns>
    private static async Task RunTrialsAsync()
    {
        var changed = Array.ConvertAll(Original, static bytes => (byte[])bytes.Clone());

        foreach (var bytes in changed)
        {
            bytes[0] = (byte)'B';
        }

        var single = (byte[][])Original.Clone();

        single[Middle] = changed[Middle];

        var results = new Dictionary<(string Mode, bool Full), List<double[]>>();

        await Console.Out.WriteLineAsync($"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.OSDescription}, {Original.Length} pages, {TotalBytes(Original)} bytes");

        string[] modes = ["root", "page", "sql", "binary"];

        for (var sample = -1; sample < Samples; sample++)
        {
            for (var index = 0; index < modes.Length; index++)
            {
                var mode = modes[(index + sample + 1) % modes.Length];
                foreach (var full in new[] { sample % Second == 0, sample % Second != 0 })
                {
                    var key = (mode, full);
                    var measure = await TrialAsync(mode, full ? changed : single, full);
                    if (sample < 0)
                    {
                        results.Add(key, []);
                        await Console.Out.WriteLineAsync($"Verified {key}");
                        continue;
                    }

                    results[key].Add(measure);
                }
            }
        }

        await ReportAsync(results);
    }

    /// <summary>Seed in a separate process so writes cannot prime the reader's pool.</summary>
    /// <param name="args">Mode and checkpoint path.</param>
    /// <returns>Diagnostic completion.</returns>
    /// <exception cref="ArgumentException">Unknown mode or missing path.</exception>
    /// <exception cref="IOException">Checkpoint already exists.</exception>
    private static async Task DiagnoseAsync(string[] args)
    {
        if (args is not [("seed" or "open" or "collect" or "heap" or ParseMode), var path])
        {
            throw new ArgumentException("Expected seed|open|collect|heap|parse and checkpoint path.", nameof(args));
        }

        var mode = args[0];
        if (mode == "seed")
        {
            if (File.Exists(path) || Directory.Exists($"{path}.wal"))
            {
                throw new IOException("Use a fresh checkpoint path.");
            }

            await using var file = await DatabaseFile.OpenAsync(path, Schema, Token);
            await CommitAsync(file, Original, true, "root", true);
            await file.CheckpointAsync(Token);
            return;
        }

        await RunOpensAsync(mode, path);
    }

    /// <summary>Report process settings and individual observations.</summary>
    /// <param name="mode">Measurement policy.</param>
    /// <param name="path">Seeded checkpoint.</param>
    /// <returns>Measurement completion.</returns>
    private static async Task RunOpensAsync(string mode, string path)
    {
        var length = new FileInfo(path).Length;
        var info = GC.GetGCMemoryInfo();
        await Console.Out.WriteLineAsync(
            $"# {RuntimeInformation.FrameworkDescription} {RuntimeInformation.OSDescription} cpu={Environment.ProcessorCount} server={System.Runtime.GCSettings.IsServerGC}");
        await Console.Out.WriteLineAsync($"# available={info.TotalAvailableMemoryBytes} high={info.HighMemoryLoadThresholdBytes} file={length} packed={TotalBytes(Original)}");
        if (mode == ParseMode)
        {
            await Console.Out.WriteLineAsync(ProbeParser(path));
            return;
        }

        await Console.Out.WriteLineAsync("mode,index,ms,allocated,gen0,gen1,gen2,retained,transient,disposedDelta");
        const int WarmOpens = 12;
        for (var index = 0; index <= WarmOpens; index++)
        {
            if (index > 0 && mode == "collect")
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
            }

            var baseline = mode == "heap" ? GC.GetTotalMemory(true) : (long?)null;
            var row = await MeasureOpenAsync(path, baseline);
            var disposed = baseline.HasValue ? GC.GetTotalMemory(true) - baseline : null;
            await Console.Out.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{mode},{index},{row.Ms:F3},{row.Bytes},{row.G0},{row.G1},{row.G2},{row.Live},{row.Bytes - row.Live},{disposed}"));
        }
    }

    /// <summary>End the file lifetime before measuring the post-disposal heap in the caller.</summary>
    /// <param name="path">Seeded checkpoint.</param>
    /// <param name="baseline">Collected heap before open, if requested.</param>
    /// <returns>Time, allocations, collections and optional retained bytes.</returns>
    /// <exception cref="InvalidDataException">Unexpected version or pages.</exception>
    private static async Task<(double Ms, long Bytes, int G0, int G1, int G2, long? Live)> MeasureOpenAsync(string path, long? baseline)
    {
        var g0 = GC.CollectionCount(0);
        var g1 = GC.CollectionCount(1);
        const int GenTwo = 2;
        var g2 = GC.CollectionCount(GenTwo);
        var start = Start();
        await using var file = await DatabaseFile.OpenAsync(path, Schema, Token);
        var ms = Stopwatch.GetElapsedTime(start.Time).TotalMilliseconds;
        var allocated = GC.GetTotalAllocatedBytes(true) - start.Bytes;
        g0 = GC.CollectionCount(0) - g0;
        g1 = GC.CollectionCount(1) - g1;
        g2 = GC.CollectionCount(GenTwo) - g2;
        var live = baseline.HasValue ? GC.GetTotalMemory(true) - baseline : null;
        if (file.Current.Version != 1 || VerifyTyped(file.Current, Original, "root") != Original.Length)
        {
            throw new InvalidDataException();
        }

        return (ms, allocated, g0, g1, g2, live);
    }

    /// <summary>Isolate legacy DOM parsing on one thread and withhold its expected pool bucket.</summary>
    /// <param name="path">Seeded checkpoint.</param>
    /// <returns>Allocation counts and bucket length.</returns>
    private static string ProbeParser(string path)
    {
        var payload = File.ReadAllBytes(path).AsMemory(System.Security.Cryptography.SHA256.HashSizeInBytes);

        var cold = ParseBytes(payload);
        var reused = ParseBytes(payload);
        var buffer = ArrayPool<byte>.Shared.Rent(payload.Length);
        var bucket = buffer.Length;
        long withheld;
        try
        {
            withheld = ParseBytes(payload);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return $"cold,reused,withheld,released,bucket{Environment.NewLine}{cold},{reused},{withheld},{ParseBytes(payload)},{bucket}";
    }

    /// <summary>Measure the same memory overload as journal recovery, excluding file I/O and codec.</summary>
    /// <param name="payload">Checkpoint JSON.</param>
    /// <returns>Thread allocation during parsing.</returns>
    private static long ParseBytes(ReadOnlyMemory<byte> payload)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        using var document = JsonDocument.Parse(payload);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>Prints paired median and p95 columns for each trial.</summary>
    /// <param name="results">Samples grouped by layout and update scope.</param>
    /// <returns>Output completion.</returns>
    private static async Task ReportAsync(Dictionary<(string Mode, bool Full), List<double[]>> results)
    {
        await Console.Out.WriteLineAsync("mode full | commit ms/B | WAL B | checkpoint ms/B allocated | file B | open ms/B | verified ms/B | growth B");

        foreach (var (key, rows) in results)
        {
            await Console.Out.WriteAsync($"{key}");
            for (var i = 0; i < rows[0].Length; i++)
            {
                var values = rows.ConvertAll(row => row[i]).ToArray();
                Array.Sort(values);
                await Console.Out.WriteAsync($" {values[Samples / Second]:0.###}/{values[(int)Math.Ceiling(Samples * Tail) - 1]:0.###}");
            }

            await Console.Out.WriteLineAsync();
        }
    }

    /// <summary>Captures process allocation and clock baselines.</summary>
    /// <returns>Allocation and time baselines.</returns>
    private static (long Bytes, long Time) Start() => (GC.GetTotalAllocatedBytes(true), Stopwatch.GetTimestamp());

    /// <summary>Records elapsed time and managed bytes.</summary>
    /// <param name="start">Baselines.</param>
    /// <param name="values">Metric vector.</param>
    /// <param name="index">Position.</param>
    private static void Stop((long Bytes, long Time) start, double[] values, int index)
    {
        values[index] = Stopwatch.GetElapsedTime(start.Time).TotalMilliseconds;
        values[index + 1] = GC.GetTotalAllocatedBytes(true) - start.Bytes;
    }

    /// <summary>Measures a checkpointed catalog update.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="expected">Expected ordered pages.</param>
    /// <param name="full">Whether all pages change.</param>
    /// <param name="mode">Layout name.</param>
    /// <returns>Measurements in milliseconds and bytes.</returns>
    /// <exception cref="InvalidDataException">Unexpected file, version or page contents.</exception>
    private static async Task<double[]> TypedAsync(string path, byte[][] expected, bool full, string mode)
    {
        var result = new double[11];
        await using (var file = await DatabaseFile.OpenAsync(path, Schema, Token))
        {
            await CommitAsync(file, Original, true, mode, true);
            await file.CheckpointAsync(Token);
            var start = Start();
            await CommitAsync(file, expected, full, mode, false);
            Stop(start, result, 0);
            result[2] = JournalSize(path);
            start = Start();
            await file.CheckpointAsync(Token);
            Stop(start, result, CheckpointTime);
            result[5] = new FileInfo(path).Length;
        }

        var open = Start();
        await using var reopened = await DatabaseFile.OpenAsync(path, Schema, Token);
        Stop(open, result, OpenTime);
        var snapshot = reopened.Current;
        if (snapshot.Version != Second)
        {
            throw new InvalidDataException();
        }

        if (mode != "root" && snapshot.Open(Headers).Current.Rows[Root] != new Header(Root, Second, expected.Length))
        {
            throw new InvalidDataException();
        }

        await VerifyAsync(snapshot, expected, mode);
        Stop(open, result, VerifiedTime);
        return result;
    }

    /// <summary>Stages an atomic generation.</summary>
    /// <param name="file">Open catalog.</param>
    /// <param name="data">Input pages.</param>
    /// <param name="full">Whether all pages change.</param>
    /// <param name="mode">Layout name.</param>
    /// <param name="seed">Whether to create tables.</param>
    /// <returns>Operation completion.</returns>
    private static async Task CommitAsync(DatabaseFile file, byte[][] data, bool full, string mode, bool seed) =>
        await file.WriteAsync(
            async (tx, ct) =>
            {
                if (mode == "root")
                {
                    var table = seed ? tx.Create(Roots) : tx.Open(Roots);
                    await table.UpsertAsync([new(Root, 1, Array.ConvertAll(data, static p => (byte[])p.Clone()))], ct);
                    return;
                }

                var header = seed ? tx.Create(Headers) : tx.Open(Headers);
                await header.UpsertAsync([new(Root, seed ? 1 : Second, data.Length)], ct);
                var indexes = new int[full ? data.Length : 1];
                for (var i = 0; i < indexes.Length; i++)
                {
                    indexes[i] = full ? i : Middle;
                }

                if (mode == "page")
                {
                    var table = seed ? tx.Create(Pages) : tx.Open(Pages);
                    await table.UpsertAsync(Array.ConvertAll(indexes, i => new Page(Root, i, (byte[])data[i].Clone())), ct);
                    return;
                }

                if (seed)
                {
                    await tx.ExecuteSqlAsync("CREATE TABLE chunks (r VARCHAR, n INTEGER, payload BLOB, PRIMARY KEY(r,n))", ct);
                }

                // Project mutable input to an owned Blob before binding the immutable parameter.
                var columns = new Dictionary<string, Func<int, object?>> { [Payload] = i => data[i], ["n"] = static i => i };
                await foreach (var row in indexes.ToAsyncEnumerable().QuerySql("SELECT n, payload::BLOB AS b FROM data", columns, ct))
                {
                    await Insert.Bind(row["n"], row["b"]).ExecuteAsync(tx, ct);
                }
            },
            Token);

    /// <summary>Measures an append-only binary generation.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="expected">Expected ordered pages.</param>
    /// <param name="full">Whether all pages change.</param>
    /// <returns>Measurements in milliseconds and bytes.</returns>
    /// <exception cref="InvalidDataException">Unexpected file, version or page contents.</exception>
    private static async Task<double[]> BinaryAsync(string path, byte[][] expected, bool full)
    {
        const int Budget = 1024 * 1024;
        var result = new double[11];
        await using (var db = await PagedDatabase.OpenAsync(path, Columns, Budget, Token))
        {
            await db.AppendAsync(Pack(Original, true, 0).ToAsyncEnumerable(), Token);
            var before = new FileInfo(path).Length;
            var start = Start();
            await db.AppendAsync(Pack(expected, full, 1).ToAsyncEnumerable(), Token);
            Stop(start, result, 0);
            result[5] = new FileInfo(path).Length;
            result[10] = result[5] - before;
        }

        var open = Start();
        await using var reopened = await PagedDatabase.OpenAsync(path, Columns, Budget, Token);
        Stop(open, result, OpenTime);
        var pool = System.Buffers.ArrayPool<byte>.Shared;
        var scratch = pool.Rent(PageSize * (Width + 1));
        try
        {
            if (reopened.Current.Version != Second)
            {
                throw new InvalidDataException();
            }

            await ScanAsync(reopened, expected, full, scratch);
        }
        finally
        {
            pool.Return(scratch);
        }

        Stop(open, result, VerifiedTime);
        return result;
    }

    /// <summary>Encodes ordered chunks in fixed-width integer rows.</summary>
    /// <param name="data">Input pages.</param>
    /// <param name="full">Whether all pages change.</param>
    /// <param name="generation">Generation ordinal.</param>
    /// <returns>Rows valid until the next iteration.</returns>
    private static IEnumerable<long[]> Pack(byte[][] data, bool full, int generation)
    {
        // AppendAsync clones each row before advancing. Reuse the same exact-width scratch row.
        var buffer = new long[Columns];
        for (var i = full ? 0 : Middle; i < (full ? data.Length : Middle + 1); i++)
        {
            for (var offset = 0; offset < data[i].Length; offset += Chunk)
            {
                buffer[0] = (((generation * data.Length) + i) * Stride) + (offset / Chunk);
                var length = Math.Min(Chunk, data[i].Length - offset);
                Array.Clear(buffer, 1, Columns - 1);
                data[i].AsSpan(offset, length).CopyTo(MemoryMarshal.AsBytes(buffer.AsSpan(1)));
                yield return buffer;
            }
        }
    }

    /// <summary>Builds the fixed-size file-name corpus.</summary>
    /// <returns>Packed pages.</returns>
    private static byte[][] CreatePages()
    {
        var packed = new List<byte[]>();
        for (var first = 0; first < Entries; first += PageSize)
        {
            var page = new StringBuilder();
            for (var i = first; i < Math.Min(first + PageSize, Entries); i++)
            {
                var name = $"A/RepeatedDirectory{i % Directories:D2}/Entry{i:D6}.txt";
                _ = page.Append(name.PadRight(i < LongNames ? Width : Width - 1, '_')).Append('\0');
            }

            packed.Add(Encoding.UTF8.GetBytes(page.ToString()));
        }

        return packed.ToArray();
    }

    /// <summary>Counts input bytes.</summary>
    /// <param name="data">Input pages.</param>
    /// <returns>Total payload length.</returns>
    private static int TotalBytes(byte[][] data)
    {
        var total = 0;
        foreach (var page in data)
        {
            total += page.Length;
        }

        return total;
    }

    /// <summary>Requires a single published segment.</summary>
    /// <param name="path">Database file.</param>
    /// <returns>Segment length.</returns>
    /// <exception cref="InvalidDataException">Unexpected file, version or page contents.</exception>
    private static long JournalSize(string path) =>
        Directory.GetFiles($"{path}.wal", "*.wal") is [var segment] ? new FileInfo(segment).Length : throw new InvalidDataException();

    /// <summary>Checks the recovered page set.</summary>
    /// <param name="snapshot">Pinned catalog.</param>
    /// <param name="expected">Expected ordered pages.</param>
    /// <param name="mode">Layout name.</param>
    /// <returns>Operation completion.</returns>
    /// <exception cref="InvalidDataException">Unexpected file, version or page contents.</exception>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, byte[][] expected, string mode)
    {
        var count = 0;
        if (mode == "sql")
        {
            await foreach (var row in snapshot.QuerySql("SELECT n, payload FROM chunks WHERE r = 'root-1' ORDER BY n", Token))
            {
                if (Convert.ToInt32(row["n"]) != count || !((Blob)row[Payload]!).Bytes.SequenceEqual(expected[count]))
                {
                    throw new InvalidDataException();
                }

                count++;
            }
        }
        else
        {
            count = VerifyTyped(snapshot, expected, mode);
        }

        if (count != expected.Length)
        {
            throw new InvalidDataException();
        }
    }

    /// <summary>Maps append order to a logical page ordinal.</summary>
    /// <param name="index">Position.</param>
    /// <param name="count">Pages per root.</param>
    /// <param name="full">Whether all pages change.</param>
    /// <returns>Logical page number.</returns>
    private static int PageNumber(int index, int count, bool full) => index < count || full ? index % count : Middle;

    /// <summary>Reassembles each generation into pooled scratch space.</summary>
    /// <param name="reopened">Reopened store.</param>
    /// <param name="expected">Expected ordered pages.</param>
    /// <param name="full">Whether all pages change.</param>
    /// <param name="scratch">Rented page buffer.</param>
    /// <returns>Operation completion.</returns>
    /// <exception cref="InvalidDataException">Unexpected file, version or page contents.</exception>
    private static async Task ScanAsync(PagedDatabase reopened, byte[][] expected, bool full, byte[] scratch)
    {
        var total = Original.Length + (full ? expected.Length : 1);
        var index = 0;
        var offset = 0;
        await foreach (var row in reopened.Current.ScanAsync(Token))
        {
            var number = PageNumber(index, Original.Length, full);
            var bytes = index < Original.Length ? Original[number] : expected[number];
            var key = (((index < Original.Length ? 0 : Original.Length) + number) * Stride) + (offset / Chunk);
            if (row[0] != key)
            {
                throw new InvalidDataException("Unexpected generation or chunk order.");
            }

            var length = Math.Min(Chunk, bytes.Length - offset);
            MemoryMarshal.AsBytes(row.AsSpan(1))[..length].CopyTo(scratch.AsSpan(offset));
            offset += length;
            if (offset != bytes.Length)
            {
                continue;
            }

            if (!scratch.AsSpan(0, offset).SequenceEqual(bytes))
            {
                throw new InvalidDataException();
            }

            index++;
            offset = 0;
        }

        if (offset != 0 || index != total)
        {
            throw new InvalidDataException();
        }
    }

    /// <summary>Compares ordered typed rows.</summary>
    /// <param name="snapshot">Pinned catalog.</param>
    /// <param name="expected">Expected ordered pages.</param>
    /// <param name="mode">Layout name.</param>
    /// <returns>Verified page count.</returns>
    /// <exception cref="InvalidDataException">Unexpected file, version or page contents.</exception>
    private static int VerifyTyped(DatabaseSnapshot snapshot, byte[][] expected, string mode)
    {
        var bundle = mode == "root" ? snapshot.Open(Roots).Current.Rows[Root] : null;
        var rows = bundle is null ? snapshot.Open(Pages).Current.Rows : null;
        var count = bundle?.Pages.Length ?? rows!.Count;
        for (var i = 0; i < count; i++)
        {
            var bytes = bundle?.Pages[i] ?? rows![(Root, i)].Bytes;
            if (!bytes.AsSpan().SequenceEqual(expected[i]))
            {
                throw new InvalidDataException();
            }
        }

        return count;
    }

    /// <summary>Runs a trial in a fresh private directory.</summary>
    /// <param name="mode">Storage layout.</param>
    /// <param name="expected">Expected payloads.</param>
    /// <param name="full">Whether to update every page.</param>
    /// <returns>Measured sample.</returns>
    private static async Task<double[]> TrialAsync(string mode, byte[][] expected, bool full)
    {
        var directory = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, $"cache-{Guid.NewGuid():N}"));
        try
        {
            var path = Path.Combine(directory.FullName, "index.dbrx");
            return mode == "binary" ? await BinaryAsync(path, expected, full) : await TypedAsync(path, expected, full, mode);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
