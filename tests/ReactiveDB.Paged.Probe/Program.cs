// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB.Paged;
using ReactiveDB.Paged.Probe;

const int defaultRows = 2_000_000;

const int columns = 2;

const int cacheBytes = 65_536;

const int pageBytes = 16_384;

const int modulus = 100;

const int threshold = 90;

var rows = args.Length == 0 ? defaultRows : int.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);

ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);

var create = args is [_, "create", _];

var verify = args is [_, "verify", _];

var path = create || verify ? args[2] : Path.Combine(Path.GetTempPath(), $"reactivedb-paged-probe-{Guid.NewGuid():N}.dbrx");

try
{
    if (!verify)
    {
        if (File.Exists(path))
        {
            throw new IOException("The probe requires a new file.");
        }

        await using var database = await PagedDatabase.OpenAsync(path, columns, cacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(Rows(rows), CancellationToken.None);
    }

    var fileBytes = new FileInfo(path).Length;
    const int commitSlots = 2;
    var dataPages = (fileBytes / pageBytes) - commitSlots;
    var watch = Stopwatch.StartNew();
    await using var reopened = await PagedDatabase.OpenAsync(path, columns, cacheBytes, CancellationToken.None);
    await ReportAsync("reopen", watch, reopened);
    var expected = ((long)rows / modulus * (modulus - threshold)) + Math.Max(0, (rows % modulus) - threshold);
    watch.Restart();
    var actual = await reopened.Current.CountAtLeastAsync(1, threshold, CancellationToken.None);
    if (actual != expected || reopened.Misses != dataPages)
    {
        throw new InvalidDataException("Threshold count differs from the generated data.");
    }

    await ReportAsync("column-scan", watch, reopened);
    watch.Restart();
    long scanned = 0;
    await foreach (var row in reopened.Current.ScanAsync(CancellationToken.None))
    {
        if (row[0] != scanned || row[1] != scanned % modulus)
        {
            throw new InvalidDataException("Streamed row differs from the generated data.");
        }

        scanned++;
    }

    if (scanned != rows || reopened.Misses + reopened.Hits != dataPages + dataPages)
    {
        throw new InvalidDataException("Scan omitted generated rows.");
    }

    await ReportAsync("row-scan", watch, reopened);
    await Console.Out.WriteLineAsync($"scanned={scanned} atLeast90={actual}");
    await reopened.DisposeAsync();
    await CheckLookupsAsync(path, rows);
    await new SqlProbe(path, rows, dataPages, cacheBytes, modulus).RunAsync();
    await Console.Out.WriteLineAsync($"rows={rows} fileBytes={new FileInfo(path).Length} vector={System.Numerics.Vector.IsHardwareAccelerated} "
        + $"heapLimit={GC.GetGCMemoryInfo().TotalAvailableMemoryBytes}");
    if (args.Length > 1 && args[1] == "constrained")
    {
        await RequireConstraintAsync(new FileInfo(path).Length);
    }
}
finally
{
    if (!create && !verify)
    {
        File.Delete(path);
    }
}

static async Task CheckLookupsAsync(string path, int rows)
{
    // Each search path has at most 32 pages. This cache keeps the paths of all warm keys.
    const int warmKeys = 4;
    const int warmCacheBytes = warmKeys * 32 * pageBytes;
    const int coldKeys = 64;
    const int warmRounds = 1_000;
    var watch = new Stopwatch();
    var mostPages = 0L;
    for (var index = 0; index < coldKeys; index++)
    {
        // A new page cache makes the lookup cold. The file cache of the operating system is not cleared.
        await using var cold = await PagedDatabase.OpenAsync(path, columns, cacheBytes, CancellationToken.None);
        watch.Start();
        await CheckRowAsync(cold, (long)(rows - 1) * index / (coldKeys - 1));
        watch.Stop();
        mostPages = Math.Max(mostPages, cold.Misses);
        if (index == coldKeys - 1)
        {
            await ReportAsync("cold-lookup", watch, cold);
        }
    }

    // A binary search over n pages reads at most log2(n) + 1 of them.
    var pages = new FileInfo(path).Length / pageBytes;
    var limit = long.Log2(pages) + 1;
    await Console.Out.WriteLineAsync($"cold-lookup keys={coldKeys} mostPages={mostPages} limit={limit} filePages={pages}");
    if (mostPages > limit)
    {
        throw new InvalidDataException("A cold lookup read too many pages.");
    }

    await using var warm = await PagedDatabase.OpenAsync(path, columns, warmCacheBytes, CancellationToken.None);
    for (var key = 0; key < warmKeys; key++)
    {
        await CheckRowAsync(warm, (long)(rows - 1) * key / (warmKeys - 1));
    }

    var loaded = warm.Misses;
    watch.Restart();
    for (var index = 0; index < warmRounds * warmKeys; index++)
    {
        await CheckRowAsync(warm, (long)(rows - 1) * (index % warmKeys) / (warmKeys - 1));
    }

    watch.Stop();
    await Console.Out.WriteLineAsync($"warm-lookup keys={warmKeys} lookups={warmRounds * warmKeys} microsecondsEach={watch.Elapsed.TotalMicroseconds / (warmRounds * warmKeys):F2} "
        + $"pagesLoaded={loaded} pagesReadWarm={warm.Misses - loaded} residentBytes={warm.ResidentBytes}");
    if (warm.Misses != loaded || warm.ResidentBytes > warmCacheBytes)
    {
        throw new InvalidDataException("A warm lookup read a page.");
    }
}

static async Task CheckRowAsync(PagedDatabase database, long key)
{
    var row = await database.Current.FindAsync(key, CancellationToken.None);
    if (row is null || row[0] != key || row[1] != key % modulus)
    {
        throw new InvalidDataException("Lookup differs from the generated data.");
    }
}

static async Task RequireConstraintAsync(long fileBytes)
{
    // The limit of a control group includes the file cache. The counters show that the kernel enforced it.
    const string group = "/sys/fs/cgroup/";
    var limit = (await File.ReadAllTextAsync($"{group}memory.max")).Trim();
    var peak = (await File.ReadAllTextAsync($"{group}memory.peak")).Trim();
    var events = (await File.ReadAllTextAsync($"{group}memory.events")).Trim().ReplaceLineEndings(" ");
    var swap = (await File.ReadAllTextAsync($"{group}memory.swap.max")).Trim();
    await Console.Out.WriteLineAsync($"cgroup memory.max={limit} memory.swap.max={swap} memory.peak={peak} fileBytes={fileBytes} memory.events: {events}");
    if (!long.TryParse(limit, System.Globalization.CultureInfo.InvariantCulture, out var bytes) || bytes >= fileBytes || swap != "0")
    {
        throw new InvalidOperationException("The memory limit is not smaller than the file.");
    }
}

static async IAsyncEnumerable<long[]> Rows(int count)
{
    await Task.CompletedTask;
    for (long key = 0; key < count; key++)
    {
        yield return [key, key % modulus];
    }
}

static async Task ReportAsync(string operation, Stopwatch watch, PagedDatabase database)
{
    if (database.ResidentBytes > cacheBytes)
    {
        throw new InvalidDataException("Cache exceeded its configured budget.");
    }

    using var process = Process.GetCurrentProcess();
    await Console.Out.WriteLineAsync($"operation={operation} milliseconds={watch.Elapsed.TotalMilliseconds:F2} residentBytes={database.ResidentBytes} "
        + $"managedBytes={GC.GetTotalMemory(false)} peakWorkingSetBytes={process.PeakWorkingSet64} hits={database.Hits} misses={database.Misses}");
}
