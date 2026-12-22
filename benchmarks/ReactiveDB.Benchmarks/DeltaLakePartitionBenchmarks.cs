// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares reading all Delta files with selecting four of sixteen partitions.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Delta Lake partition scans")]
public class DeltaLakePartitionBenchmarks
{
    /// <summary>Number of partition files in the snapshot.</summary>
    private const int FileCount = 16;

    /// <summary>Rows in each Parquet file.</summary>
    private const int RowsPerFile = 256;

    /// <summary>Number of selected site partitions.</summary>
    private const int SelectedCount = 4;

    /// <summary>Resources addressed by the Delta resolver.</summary>
    private readonly Dictionary<string, byte[]> _resources = [];

    /// <summary>Loaded snapshot, shared across measured operations.</summary>
    private DeltaLakeSnapshot _snapshot = null!;

    /// <summary>Creates a partitioned Delta log and real Parquet data.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var rows = new IReadOnlyDictionary<string, object?>[RowsPerFile];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["value"] = index };
        }

        await using var parquet = new MemoryStream();
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { ["value"] = typeof(int) }, parquet, CancellationToken.None);
        var data = parquet.ToArray();
        var log = new StringBuilder();
        _ = log.AppendLine("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2}}")
            .AppendLine("{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[\"site\"],"
                + "\"schemaString\":\"{\\\"type\\\":\\\"struct\\\",\\\"fields\\\":["
                + "{\\\"name\\\":\\\"site\\\",\\\"type\\\":\\\"integer\\\",\\\"nullable\\\":true,\\\"metadata\\\":{}},"
                + "{\\\"name\\\":\\\"value\\\",\\\"type\\\":\\\"integer\\\",\\\"nullable\\\":true,\\\"metadata\\\":{}}]}\",\"configuration\":{}}}");
        for (var site = 0; site < FileCount; site++)
        {
            var value = site.ToString(CultureInfo.InvariantCulture);
            var path = $"site={value}/part.parquet";
            _resources.Add(path, data);
            _ = log.AppendLine($"{{\"add\":{{\"path\":\"{path}\",\"partitionValues\":{{\"site\":\"{value}\"}}}}}}");
        }

        _resources.Add("_delta_log/00000000000000000000.json", Encoding.UTF8.GetBytes(log.ToString()));
        _snapshot = await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None);
    }

    /// <summary>Reads every file in the snapshot.</summary>
    /// <returns>The number of rows read.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> FullScan() => _snapshot.ReadAsync(Resolve, CancellationToken.None).CountAsync();

    /// <summary>Reads only the first four site partitions.</summary>
    /// <returns>The number of rows read.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> SelectedPartitions() => _snapshot.ReadPartitionsAsync(Resolve, static values => values["site"] is int site && site < SelectedCount, CancellationToken.None).CountAsync();

    /// <summary>Opens an independent stream for a snapshot resource.</summary>
    /// <param name="path">Relative resource path.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>A readable resource stream.</returns>
    private ValueTask<Stream> Resolve(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(new MemoryStream(_resources[path], writable: false));
    }
}
