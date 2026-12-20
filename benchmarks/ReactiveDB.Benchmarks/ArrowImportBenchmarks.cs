// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares bounded row and column projections into a fresh typed table.</summary>
[System.Diagnostics.DebuggerDisplay("Arrow import rows = {Rows}")]
[MemoryDiagnoser]
public class ArrowImportBenchmarks
{
    /// <summary>Sensor sequence column.</summary>
    private const string Sequence = "sequence";

    /// <summary>Measured value column.</summary>
    private const string Reading = "reading";

    /// <summary>Encoded input shared by both import paths.</summary>
    private byte[] _input = [];

    /// <summary>Exact input budgets for one complete import.</summary>
    private ArrowReadLimits _limits = null!;

    /// <summary>Gets or sets the number of readings per import.</summary>
    [Params(128, 4096)]
    public int Rows { get; set; }

    /// <summary>Encodes one fixture and verifies every imported key and value before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">An import returned incorrect data or a partial snapshot.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        var columns = new Dictionary<string, Type> { [Sequence] = typeof(int), [Reading] = typeof(long) };
        var rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [Sequence] = index, [Reading] = ~(long)index };
        }

        await using var source = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), columns, source, CancellationToken.None);
        _input = source.ToArray();
        _limits = new(_input.Length, Rows, (long)Rows * columns.Count);
        var baseline = await RowImport();
        var direct = await BatchImport();
        if (baseline.Version != 1 || direct.Version != 1 || baseline.Rows.Count != Rows || direct.Rows.Count != Rows)
        {
            throw new InvalidOperationException("Expected a single complete import per table.");
        }

        for (var index = 0; index < Rows; index++)
        {
            var expected = (index, ~(long)index);
            if (baseline.Rows[index] != expected || direct.Rows[index] != expected)
            {
                throw new InvalidOperationException("Imported reading differs from its encoded value.");
            }
        }
    }

    /// <summary>Projects the bounded dictionary stream into typed rows.</summary>
    /// <returns>The committed snapshot.</returns>
    [Benchmark(Baseline = true)]
    public async Task<Table<int, (int Sequence, long Reading)>.Snapshot> RowImport()
    {
        await using var source = new MemoryStream(_input, false);
        var table = new Table<int, (int Sequence, long Reading)>(static row => row.Sequence);
        var rows = ArrowIpc.ReadStreamAsync(source, _limits, CancellationToken.None);
        _ = await table.InsertFromAsync(rows.Select(static row => ((int)row[Sequence]!, (long)row[Reading]!)), CancellationToken.None);
        return table.Current;
    }

    /// <summary>Projects bounded managed batches directly into typed rows.</summary>
    /// <returns>The committed snapshot.</returns>
    [Benchmark]
    public async Task<Table<int, (int Sequence, long Reading)>.Snapshot> BatchImport()
    {
        await using var source = new MemoryStream(_input, false);
        var table = new Table<int, (int Sequence, long Reading)>(static row => row.Sequence);
        _ = await table.InsertArrowStreamAsync(source, _limits, static (batch, row) => ((int)batch.GetValue(row, 0)!, (long)batch.GetValue(row, 1)!), CancellationToken.None);
        return table.Current;
    }
}
