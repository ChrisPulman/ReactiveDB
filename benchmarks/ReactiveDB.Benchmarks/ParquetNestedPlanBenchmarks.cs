// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized physical planning of inspected schema rows.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Schema rows = {_schema.Count}")]
public class ParquetNestedPlanBenchmarks
{
    /// <summary>Public schema input.</summary>
    private IReadOnlyList<ParquetSchemaRow> _schema = [];

    /// <summary>Inspects a fixture outside the measured operation.</summary>
    /// <returns>The setup task.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var file = await new ParquetWriteBenchmarks().Write();
        await using var stream = new MemoryStream(file, writable: false);
        _schema = await Parquet.ReadSchemaAsync(stream, CancellationToken.None);
    }

    /// <summary>Creates and consumes the complete leaf plan.</summary>
    /// <returns>The materialized leaf count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Plan() => ParquetNestedPlan.Create(_schema, CancellationToken.None).Leaves.Count;
}
