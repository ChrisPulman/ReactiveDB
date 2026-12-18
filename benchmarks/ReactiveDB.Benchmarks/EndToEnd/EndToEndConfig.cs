// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Exporters.Csv;
using BenchmarkDotNet.Exporters.Json;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Adds allocation, distribution and export settings shared by the end-to-end workloads.</summary>
/// <remarks>Percentile columns summarize per-iteration operation means, not individual request latencies.</remarks>
public sealed class EndToEndConfig : ManualConfig
{
    /// <summary>Initializes a new instance of the <see cref="EndToEndConfig"/> class.</summary>
    public EndToEndConfig()
    {
        _ = AddDiagnoser(MemoryDiagnoser.Default);
        _ = AddColumn(StatisticColumn.Min, StatisticColumn.P50, StatisticColumn.P95, StatisticColumn.Max, StatisticColumn.OperationsPerSecond);
        _ = AddExporter(JsonExporter.Full, CsvExporter.Default, MarkdownExporter.GitHub);
    }
}
