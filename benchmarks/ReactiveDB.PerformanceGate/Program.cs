// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using ReactiveDB;
using ReactiveDB.Benchmarks.EndToEnd;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const string Header = "workload\toperations\telapsed_ns\tallocated_bytes";

const string Short = "short";

const int ScalarBatch = 256;

const int QueryBatch = 8;

const int StorageBatch = 2;

const int Readers = 4;

const int Warmups = 3;

const long ScalarResult = 42;

const int ShortSamples = 9;

const int LongSamples = 25;

const decimal TimeLimit = 1.15M;

const decimal AllocationLimit = 1.10M;

const decimal NanosecondsPerSecond = 1_000_000_000M;

var output = Console.Out;

int[] sizes = [1024, 16_384];

string[] microCases = ["ScalarSql", "NestedCommentSql"];

string[] databaseCases =
[
    "PointReads", "ConcurrentPointReads", "RangeRead", "NonselectiveScan",
    "InnerJoin", "LeftJoin", "StatusAggregate", "RegionJoinAggregate",
    "AppendUpdateDelete", "ReopenAndScan",
];

var expected = new Dictionary<string, int>(StringComparer.Ordinal);

foreach (var name in microCases)
{
    expected.Add($"{name}/1", ScalarBatch);
}

foreach (var size in sizes)
{
    foreach (var name in databaseCases)
    {
        expected.Add($"{name}/{size}", BatchSize(name));
    }
}

if (args is ["compare", var baseline, var candidate, (Short or "long") and var comparisonMode])
{
    var count = comparisonMode == Short ? ShortSamples : LongSamples;
    return Compare(Read(baseline, count), Read(candidate, count));
}

if (args is not ["measure", (Short or "long") and var mode])
{
    throw new ArgumentException("Usage: measure <short|long> | compare <baseline.tsv> <candidate.tsv> <short|long>");
}

var samples = mode == Short ? ShortSamples : LongSamples;

var host = Console.Error;

await host.WriteLineAsync(
    $"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; {RuntimeInformation.ProcessArchitecture}; "
    + $"{Environment.ProcessorCount} processors; {mode}; seed 0x{EndToEndDataset.Seed:X}").ConfigureAwait(false);

await output.WriteLineAsync(Header).ConfigureAwait(false);

await MeasureAsync("ScalarSql/1", static () => ScalarAsync("SELECT 42 AS value", ScalarResult)).ConfigureAwait(false);

await MeasureAsync("NestedCommentSql/1", static () => ScalarAsync("/* outer /* inner */ */ SELECT '--/* literal */' AS value -- tail", "--/* literal */")).ConfigureAwait(false);

foreach (var size in sizes)
{
    var workloads = new EndToEndWorkloads(size);
    await using (var store = await EndToEndStore.CreateAsync(workloads, false).ConfigureAwait(false))
    {
        await store.ReopenAsync().ConfigureAwait(false);
        var snapshot = store.Require().Current;
        await MeasureAsync($"PointReads/{size}", async () => _ = await workloads.PointReadsAsync(snapshot).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"ConcurrentPointReads/{size}", async () => _ = await workloads.ConcurrentPointReadsAsync(snapshot, Readers).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"RangeRead/{size}", async () => _ = await workloads.RangeReadAsync(snapshot).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"NonselectiveScan/{size}", async () => _ = await workloads.ScanAsync(snapshot).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"InnerJoin/{size}", async () => _ = await workloads.InnerJoinAsync(snapshot).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"LeftJoin/{size}", async () => _ = await workloads.LeftJoinAsync(snapshot).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"StatusAggregate/{size}", async () => _ = await workloads.StatusAggregateAsync(snapshot).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"RegionJoinAggregate/{size}", async () => _ = await workloads.RegionAggregateAsync(snapshot).ConfigureAwait(false)).ConfigureAwait(false);
        await MeasureAsync($"AppendUpdateDelete/{size}", async () => _ = await workloads.WriteCycleAsync(store.Require()).ConfigureAwait(false)).ConfigureAwait(false);
        _ = await workloads.ScanAsync(store.Require().Current).ConfigureAwait(false);
    }

    await using var recovery = await EndToEndStore.CreateAsync(workloads, true).ConfigureAwait(false);
    await recovery.CloseAsync().ConfigureAwait(false);
    await MeasureAsync($"ReopenAndScan/{size}", async () => _ = await workloads.RecoverAsync(recovery.Path).ConfigureAwait(false)).ConfigureAwait(false);
}

return 0;

async Task MeasureAsync(string key, Func<Task> operation)
{
    var batch = expected[key];
    for (var index = -Warmups; index < samples; index++)
    {
        // Process-wide allocation accounts for async continuations and concurrent readers.
        var bytes = GC.GetTotalAllocatedBytes(precise: true);
        var start = Stopwatch.GetTimestamp();
        for (var iteration = 0; iteration < batch; iteration++)
        {
            await operation().ConfigureAwait(false);
        }

        var elapsed = Stopwatch.GetElapsedTime(start).Ticks * TimeSpan.NanosecondsPerTick;
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - bytes;
        if (index >= 0)
        {
            await output.WriteLineAsync($"{key}\t{batch}\t{elapsed}\t{allocated}").ConfigureAwait(false);
        }
    }
}

Dictionary<string, List<(decimal Ns, decimal Bytes)>> Read(string path, int count)
{
    using var lines = File.ReadLines(path).GetEnumerator();
    if (!lines.MoveNext() || !string.Equals(lines.Current, Header, StringComparison.Ordinal))
    {
        throw new InvalidDataException($"Missing measurement header in {path}.");
    }

    var measurements = new Dictionary<string, List<(decimal Ns, decimal Bytes)>>(StringComparer.Ordinal);
    foreach (var key in expected.Keys)
    {
        measurements.Add(key, []);
    }

    while (lines.MoveNext())
    {
        var (key, ns, bytes) = ParseSample(path, lines.Current);
        measurements[key].Add((ns, bytes));
    }

    foreach (var (key, values) in measurements)
    {
        if (values.Count != count)
        {
            throw new InvalidDataException($"Expected {count} samples for {key} in {path}; got {values.Count}.");
        }
    }

    return measurements;
}

(string Key, decimal Ns, decimal Bytes) ParseSample(string path, string line)
{
    const int Columns = 4;
    var fields = line.Split('\t');
    if (fields.Length != Columns || !expected.TryGetValue(fields[0], out var batch)
        || !int.TryParse(fields[1], out var operations) || operations != batch
        || !long.TryParse(fields[2], out var elapsed) || elapsed <= 0
        || !long.TryParse(fields[3], out var bytes) || bytes < 0)
    {
        throw new InvalidDataException($"Invalid measurement in {path}: {line}");
    }

    return (fields[0], (decimal)elapsed / batch, (decimal)bytes / batch);
}

int Compare(Dictionary<string, List<(decimal Ns, decimal Bytes)>> previous, Dictionary<string, List<(decimal Ns, decimal Bytes)>> current)
{
    output.WriteLine("| Workload / size | Main ns/op | PR ns/op | Main op/s | PR op/s | Main B/op | PR B/op | Result |");
    output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |");
    var pass = true;
    foreach (var key in expected.Keys)
    {
        var (mainTime, mainBytes) = Median(previous[key]);
        var (candidateTime, candidateBytes) = Median(current[key]);
        var timeRegression = candidateTime > mainTime * TimeLimit;
        var allocationRegression = candidateBytes > mainBytes * AllocationLimit;
        var result = (timeRegression, allocationRegression) switch
        {
            (true, true) => "Time and allocation",
            (true, false) => "Time",
            (false, true) => "Allocation",
            _ => "Pass",
        };
        pass &= !timeRegression && !allocationRegression;
        output.WriteLine(
            $"| {key} | {mainTime:F1} | {candidateTime:F1} | {NanosecondsPerSecond / mainTime:F1} "
            + $"| {NanosecondsPerSecond / candidateTime:F1} | {mainBytes:F1} | {candidateBytes:F1} | {result} |");
    }

    return pass ? 0 : 1;
}

static (decimal Ns, decimal Bytes) Median(List<(decimal Ns, decimal Bytes)> samples)
{
    var middle = samples.Count >> 1;
    samples.Sort(static (left, right) => left.Ns.CompareTo(right.Ns));
    var elapsed = samples[middle].Ns;
    samples.Sort(static (left, right) => left.Bytes.CompareTo(right.Bytes));
    return (elapsed, samples[middle].Bytes);
}

static int BatchSize(string name) => name is "AppendUpdateDelete" or "ReopenAndScan" ? StorageBatch : QueryBatch;

static async Task ScalarAsync(string sql, object expected)
{
    var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
    if (rows.Length != 1 || !Equals(rows[0]["value"], expected))
    {
        throw new InvalidDataException($"Unexpected scalar result: {sql}");
    }
}
