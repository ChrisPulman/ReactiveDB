#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include DirectoryCleanup.cs

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ReactiveDB;

const int UsageError = 2;

const int MaximumWriters = 64;

const int ReadInterval = 10;

const int CheckpointInterval = 250;

const int SampleInterval = 50;

const double MillisecondsPerSecond = 1000;

if (args.Length != UsageError || !int.TryParse(args[0], out var seconds) || seconds < 1 || !int.TryParse(args[1], out var writers) || writers < 1 || writers > MaximumWriters)
{
    await Console.Error.WriteLineAsync("Usage: dotnet run scripts/capacity.cs -- <seconds> <writers (1..64)>");
    return UsageError;
}

var path = Path.Combine(Path.GetTempPath(), $"reactivedb-capacity-{Guid.NewGuid():N}");

_ = Directory.CreateDirectory(path);

var databasePath = Path.Combine(path, "workload.dbrx");

var journalPath = $"{databasePath}.wal";

long samples = 0;

long incompleteSamples = 0;

long peakManagedBytes = 0;

long peakSampledWorkingSet = 0;

long peakDatabaseFileBytes = 0;

long peakJournalBytes = 0;

long peakJournalSegments = 0;

long peakStorageBytes = 0;

long committed = 0;

long reads = 0;

long notifications = 0;

long checkpoints = 0;

long latencyTicks = 0;

long maximumTicks = 0;

long conflicts = 0;

var startMemory = GC.GetTotalMemory(true);

var timer = Stopwatch.StartNew();

void Sample()
{
    var complete = true;
    long databaseFileBytes = 0;
    long journalBytes = 0;
    long journalSegments = 0;
    long storageBytes = 0;
    foreach (var storageFile in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
    {
        long length;
        try
        {
            length = new FileInfo(storageFile).Length;
        }
        catch (FileNotFoundException)
        {
            complete = false;
            continue;
        }

        storageBytes += length;
        if (storageFile == databasePath)
        {
            databaseFileBytes = length;
        }
        else if (Path.GetDirectoryName(storageFile) == journalPath)
        {
            journalBytes += length;
            journalSegments++;
        }
    }

    samples++;
    incompleteSamples += complete ? 0 : 1;
    peakManagedBytes = Math.Max(peakManagedBytes, GC.GetTotalMemory(false));
    peakSampledWorkingSet = Math.Max(peakSampledWorkingSet, Environment.WorkingSet);
    peakDatabaseFileBytes = Math.Max(peakDatabaseFileBytes, databaseFileBytes);
    peakJournalBytes = Math.Max(peakJournalBytes, journalBytes);
    peakJournalSegments = Math.Max(peakJournalSegments, journalSegments);
    peakStorageBytes = Math.Max(peakStorageBytes, storageBytes);
}

try
{
    await using (var file = await DatabaseFile.OpenAsync(databasePath, new(), CancellationToken.None))
    {
        _ = await file.ExecuteSqlAsync("CREATE TABLE workload (id BIGINT PRIMARY KEY)", CancellationToken.None);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var observer = Task.Run(async () =>
        {
            try
            {
                await foreach (var snapshot in file.WatchAsync(stop.Token))
                {
                    _ = snapshot.Version;
                    _ = Interlocked.Increment(ref notifications);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
            }
        });
        var reader = Task.Run(async () =>
        {
            using var pacing = new PeriodicTimer(TimeSpan.FromMilliseconds(ReadInterval));
            while (!stop.IsCancellationRequested && await pacing.WaitForNextTickAsync())
            {
                var snapshot = file.Current;
                await foreach (var row in snapshot.QuerySql("SELECT COUNT(*) AS n FROM workload", CancellationToken.None))
                {
                    _ = row["n"];
                }

                _ = Interlocked.Increment(ref reads);
            }
        });
        var checkpoint = Task.Run(async () =>
        {
            using var pacing = new PeriodicTimer(TimeSpan.FromMilliseconds(CheckpointInterval));
            while (!stop.IsCancellationRequested && await pacing.WaitForNextTickAsync())
            {
                await file.CheckpointAsync(CancellationToken.None);
                _ = Interlocked.Increment(ref checkpoints);
            }
        });
        var sampler = Task.Run(async () =>
        {
            using var pacing = new PeriodicTimer(TimeSpan.FromMilliseconds(SampleInterval));
            do
            {
                Sample();
            }
            while (!stop.IsCancellationRequested && await pacing.WaitForNextTickAsync());
        });
        long next = 0;
        var writing = new Task[writers];
        for (var writer = 0; writer < writers; writer++)
        {
            writing[writer] = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var id = Interlocked.Increment(ref next);
                    var began = Stopwatch.GetTimestamp();
                    try
                    {
                        _ = await file.ExecuteSqlAsync($"INSERT INTO workload VALUES ({id.ToString(CultureInfo.InvariantCulture)})", CancellationToken.None);
                    }
                    catch (InvalidOperationException exception) when (exception.Message == "Transaction conflict. The database has advanced since this transaction started.")
                    {
                        _ = Interlocked.Increment(ref conflicts);
                        continue;
                    }

                    var elapsed = Stopwatch.GetTimestamp() - began;
                    _ = Interlocked.Add(ref latencyTicks, elapsed);
                    long previous;
                    do
                    {
                        previous = Volatile.Read(ref maximumTicks);
                    }
                    while (elapsed > previous && Interlocked.CompareExchange(ref maximumTicks, elapsed, previous) != previous);
                    _ = Interlocked.Increment(ref committed);
                }
            });
        }

        await Task.WhenAll(writing);
        await Task.WhenAll(reader, observer, checkpoint, sampler);
        Sample();
    }

    long recovered = 0;
    await using (var file = await DatabaseFile.OpenAsync(databasePath, new(), CancellationToken.None))
    {
        await foreach (var row in file.Current.QuerySql("SELECT id FROM workload", CancellationToken.None))
        {
            _ = row["id"];
            recovered++;
        }
    }

    long bytes = 0;
    foreach (var metricFile in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
    {
        bytes += new FileInfo(metricFile).Length;
    }

    long peakWorkingSet;
    using (var process = Process.GetCurrentProcess())
    {
        peakWorkingSet = process.PeakWorkingSet64;
    }

    var metrics = new Dictionary<string, double>
    {
        ["seconds"] = timer.Elapsed.TotalSeconds,
        ["writers"] = writers,
        ["committed"] = committed,
        ["conflicts"] = conflicts,
        ["commitsPerSecond"] = committed / timer.Elapsed.TotalSeconds,
        ["recovered"] = recovered,
        ["snapshotReads"] = reads,
        ["watchNotifications"] = notifications,
        ["checkpoints"] = checkpoints,
        ["managedMemoryStartBytes"] = startMemory,
        ["managedMemoryEndBytes"] = GC.GetTotalMemory(false),
        ["workingSetBytes"] = Environment.WorkingSet,
        ["databaseBytes"] = bytes,
        ["resourceSamples"] = samples,
        ["incompleteResourceSamples"] = incompleteSamples,
        ["sampledPeakManagedMemoryBytes"] = peakManagedBytes,
        ["sampledPeakWorkingSetBytes"] = peakSampledWorkingSet,
        ["processPeakWorkingSetBytes"] = peakWorkingSet,
        ["sampledPeakDatabaseFileBytes"] = peakDatabaseFileBytes,
        ["sampledPeakJournalBytes"] = peakJournalBytes,
        ["sampledPeakJournalSegments"] = peakJournalSegments,
        ["sampledPeakStorageBytes"] = peakStorageBytes,
        ["allocatedBytes"] = GC.GetTotalAllocatedBytes(),
        ["maxGenerationCollections"] = GC.CollectionCount(GC.MaxGeneration),
        ["meanWriteMilliseconds"] = committed == 0 ? 0 : latencyTicks * MillisecondsPerSecond / Stopwatch.Frequency / committed,
        ["maxWriteMilliseconds"] = maximumTicks * MillisecondsPerSecond / Stopwatch.Frequency,
        ["recoveryVerified"] = committed == recovered ? 1 : 0,
    };
    await Console.Out.WriteLineAsync(JsonSerializer.Serialize(metrics, Capacity.CapacityJsonContext.Default.DictionaryStringDouble));
    return committed == recovered && committed > 0 ? 0 : 1;
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(new(path));
}

namespace Capacity
{
    /// <summary>Provides trimming-safe workload metric serialization.</summary>
    [System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, double>))]
    internal sealed partial class CapacityJsonContext : System.Text.Json.Serialization.JsonSerializerContext
    {
    }
}
