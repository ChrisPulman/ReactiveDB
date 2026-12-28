// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB.Paged;

const int defaultRows = 2_000_000;

const int columns = 2;

const int cacheBytes = 65_536;

const int modulus = 100;

const int threshold = 90;

var rows = args.Length == 0 ? defaultRows : int.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);

ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);

var path = Path.Combine(Path.GetTempPath(), $"reactivedb-paged-probe-{Guid.NewGuid():N}.dbrx");

try
{
    await using (var database = await PagedDatabase.OpenAsync(path, columns, cacheBytes, CancellationToken.None))
    {
        _ = await database.AppendAsync(Rows(rows), CancellationToken.None);
    }

    var watch = Stopwatch.StartNew();
    await using var reopened = await PagedDatabase.OpenAsync(path, columns, cacheBytes, CancellationToken.None);
    await ReportAsync("reopen", watch, reopened);
    var expected = ((long)rows / modulus * (modulus - threshold)) + Math.Max(0, (rows % modulus) - threshold);
    watch.Restart();
    var actual = await reopened.Current.CountAtLeastAsync(1, threshold, CancellationToken.None);
    if (actual != expected)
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

    if (scanned != rows)
    {
        throw new InvalidDataException("Scan omitted generated rows.");
    }

    await ReportAsync("row-scan", watch, reopened);
    watch.Restart();
    foreach (var key in new long[] { 0, rows / columns, rows - 1 })
    {
        var row = await reopened.Current.FindAsync(key, CancellationToken.None);
        if (row is null || row[0] != key || row[1] != key % modulus)
        {
            throw new InvalidDataException("Seek differs from the generated data.");
        }
    }

    await ReportAsync("seek", watch, reopened);
    await Console.Out.WriteLineAsync($"rows={rows} fileBytes={new FileInfo(path).Length} vector={System.Numerics.Vector.IsHardwareAccelerated} "
        + $"heapLimit={GC.GetGCMemoryInfo().TotalAvailableMemoryBytes}");
}
finally
{
    File.Delete(path);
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
