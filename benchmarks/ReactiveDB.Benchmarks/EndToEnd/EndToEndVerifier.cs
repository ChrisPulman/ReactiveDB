// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text.Json;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Runs every end-to-end workload once per dataset size and records a manifest of the recipe and verified results.</summary>
/// <remarks>This checks correctness and records reproducibility metadata only; it does not measure performance.</remarks>
internal static class EndToEndVerifier
{
    /// <summary>Concurrent readers checked by the verifier.</summary>
    private const int Readers = 4;

    /// <summary>Dataset sizes shared with the benchmark parameters.</summary>
    private static readonly int[] Sizes = [1024, 16_384];

    /// <summary>Verifies the workloads and writes the manifest.</summary>
    /// <param name="output">Manifest destination.</param>
    /// <returns>Completion; a mismatch throws <see cref="InvalidDataException"/>.</returns>
    internal static async Task RunAsync(Stream output)
    {
        await using var json = new Utf8JsonWriter(output, new() { Indented = true });
        json.WriteStartObject();
        json.WriteString("runtime", RuntimeInformation.FrameworkDescription);
        json.WriteString("os", RuntimeInformation.OSDescription);
        json.WriteString("architecture", RuntimeInformation.ProcessArchitecture.ToString());
        json.WriteNumber("processors", Environment.ProcessorCount);
        json.WriteString("seed", $"0x{EndToEndDataset.Seed:X}");
        json.WriteString("durability", "DatabaseFile.OpenAsync default: write-through checksummed journal segment per commit, atomic rename publication");
        json.WriteStartArray("schema");
        foreach (var statement in EndToEndDataset.Schema)
        {
            json.WriteStringValue(statement);
        }

        json.WriteEndArray();
        json.WriteStartArray("datasets");
        foreach (var size in Sizes)
        {
            var workloads = new EndToEndWorkloads(size);
            json.WriteStartObject();
            json.WriteNumber("orders", size);
            json.WriteNumber("customers", workloads.Dataset.Customers);
            json.WriteNumber("probeKeys", EndToEndDataset.ProbeCount);
            json.WriteNumber("rangeLow", workloads.Dataset.RangeLow);
            json.WriteNumber("rangeHigh", workloads.Dataset.RangeHigh);
            json.WriteStartArray("workloads");
            await using (var store = await EndToEndStore.CreateAsync(workloads, false).ConfigureAwait(false))
            {
                await store.ReopenAsync().ConfigureAwait(false);
                var snapshot = store.Require().Current;
                Write(json, "PointReads", await workloads.PointReadsAsync(snapshot).ConfigureAwait(false));
                Write(json, "ConcurrentPointReads", await workloads.ConcurrentPointReadsAsync(snapshot, Readers).ConfigureAwait(false));
                Write(json, "RangeRead", await workloads.RangeReadAsync(snapshot).ConfigureAwait(false));
                Write(json, "NonselectiveScan", await workloads.ScanAsync(snapshot).ConfigureAwait(false));
                Write(json, "InnerJoin", await workloads.InnerJoinAsync(snapshot).ConfigureAwait(false));
                Write(json, "LeftJoin", await workloads.LeftJoinAsync(snapshot).ConfigureAwait(false));
                Write(json, "StatusAggregate", await workloads.StatusAggregateAsync(snapshot).ConfigureAwait(false));
                Write(json, "RegionJoinAggregate", await workloads.RegionAggregateAsync(snapshot).ConfigureAwait(false));
                Write(json, "AppendUpdateDelete", await workloads.WriteCycleAsync(store.Require()).ConfigureAwait(false));
                Write(json, "ScanAfterWriteCycle", await workloads.ScanAsync(store.Require().Current).ConfigureAwait(false));
            }

            await using (var store = await EndToEndStore.CreateAsync(workloads, true).ConfigureAwait(false))
            {
                await store.CloseAsync().ConfigureAwait(false);
                Write(json, "ReopenAndScan", await workloads.RecoverAsync(store.Path).ConfigureAwait(false));
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>Writes one verified workload result.</summary>
    /// <param name="json">Manifest writer.</param>
    /// <param name="name">Workload name.</param>
    /// <param name="digest">Verified digest.</param>
    private static void Write(Utf8JsonWriter json, string name, ResultDigest digest)
    {
        json.WriteStartObject();
        json.WriteString("name", name);
        json.WriteNumber("rows", digest.Rows);
        json.WriteNumber("checksum", digest.Checksum);
        json.WriteEndObject();
    }
}
