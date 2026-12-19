// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using ReactiveDB;
using ReactiveDB.Benchmarks.EndToEnd;
using ReactiveDB.PerformanceGate;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const string Short = "short";

const int ScalarBatch = 256;

const int QueryBatch = 8;

const int StorageBatch = 2;

const int Readers = 4;

const int Warmups = 3;

const int ScalarResult = 42;

const int ShortSamples = 9;

const int LongSamples = 25;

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

if (args is ["compare", var baseline, var candidate, (Short or "long") and var comparisonMode, var roundsText, .. var options]
    && int.TryParse(roundsText, NumberStyles.None, CultureInfo.InvariantCulture, out var rounds) && rounds > 0)
{
    var count = (comparisonMode == Short ? ShortSamples : LongSamples) * rounds;
    return GateComparison.Run(baseline, candidate, count, expected, output, options);
}

if (args is not ["measure", (Short or "long") and var mode, .. var cases])
{
    throw new ArgumentException(
        "Usage: measure <short|long> [case ...] | compare <baseline.tsv> <candidate.tsv> <short|long> <rounds> [--failed <file>] [--only <file>]");
}

var selected = GateComparison.Select(expected, cases);

var samples = mode == Short ? ShortSamples : LongSamples;

var host = Console.Error;

await host.WriteLineAsync(
    $"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; {RuntimeInformation.ProcessArchitecture}; "
    + $"{Environment.ProcessorCount} processors; {mode}; seed 0x{EndToEndDataset.Seed:X}").ConfigureAwait(false);

await output.WriteLineAsync(GateComparison.Header).ConfigureAwait(false);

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
    if (!selected.Contains(key))
    {
        return;
    }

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

static int BatchSize(string name) => name is "AppendUpdateDelete" or "ReopenAndScan" ? StorageBatch : QueryBatch;

static async Task ScalarAsync(string sql, object expected)
{
    var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
    if (rows.Length != 1 || !Equals(rows[0]["value"], expected))
    {
        throw new InvalidDataException($"Unexpected scalar result: {sql}");
    }
}
