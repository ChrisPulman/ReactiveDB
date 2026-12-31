#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB.Paged/ReactiveDB.Paged.csproj
#:property TreatWarningsAsErrors=true
#:property PublishAot=true
#:include ../benchmarks/ReactiveDB.Benchmarks/EndToEnd/ClientCacheRows.cs

using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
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
    /// <param name="args">Optional root checkpoint diagnostic mode and path.</param>
    /// <returns>Operation completion.</returns>
    private static Task Main(string[] args) => args.Length == 0 ? RunTrialsAsync() : DiagnoseAsync(args);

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
        if (args is not [("seed" or "open" or "collect" or "heap" or "parse"), var path])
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
        if (mode == "parse")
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
                var columns = new Dictionary<string, Func<int, object?>> { ["payload"] = i => data[i], ["n"] = static i => i };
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
                if (Convert.ToInt32(row["n"]) != count || !((Blob)row["payload"]!).Bytes.SequenceEqual(expected[count]))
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
