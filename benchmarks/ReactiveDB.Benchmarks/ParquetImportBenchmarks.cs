// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares bounded full and field identifier imports into a fresh typed table.</summary>
[System.Diagnostics.DebuggerDisplay("Parquet import rows = {Rows}")]
[MemoryDiagnoser]
public class ParquetImportBenchmarks
{
    /// <summary>Sensor sequence column.</summary>
    private const string Sequence = "sequence";

    /// <summary>Measured value column.</summary>
    private const string Reading = "reading";

    /// <summary>Stable identifier for the sequence.</summary>
    private const int SequenceId = 17;

    /// <summary>Stable identifier for the reading.</summary>
    private const int ReadingId = 19;

    /// <summary>Unselected UTF-8 payload size per row.</summary>
    private const int PayloadLength = 256;

    /// <summary>Per-row allowance including length prefixes, values and definition levels.</summary>
    private const int DecodedBytesPerRow = PayloadLength + 64;

    /// <summary>Identifiers shared by all projected imports.</summary>
    private readonly Dictionary<string, int> _projection = new() { [Sequence] = SequenceId, [Reading] = ReadingId };

    /// <summary>Encoded input shared by both import paths.</summary>
    private byte[] _input = [];

    /// <summary>Shared input budgets for one complete import.</summary>
    private ParquetReadLimits _limits = null!;

    /// <summary>Gets or sets the number of readings per import.</summary>
    [Params(128, 4096)]
    public int Rows { get; set; }

    /// <summary>Encodes one fixture and verifies every imported key and value before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">An import returned incorrect data or a partial snapshot.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const string payload = "payload";
        var padding = new string('x', PayloadLength);
        ParquetField[] columns =
        [
            ParquetField.Scalar(Sequence, typeof(int)).WithFieldId(SequenceId),
            ParquetField.Scalar(Reading, typeof(long)).WithFieldId(ReadingId),
            ParquetField.Scalar(payload, typeof(string)),
        ];
        var rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [Sequence] = index, [Reading] = ~(long)index, [payload] = padding };
        }

        await using var source = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), columns, source, CancellationToken.None);
        _input = source.ToArray();
        _limits = new(_input.Length, Rows, (long)Rows * columns.Length, (long)Rows * DecodedBytesPerRow);
        var baseline = await FullImport();
        var direct = await ProjectedImport();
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

    /// <summary>Decodes every field before mapping the sequence and reading.</summary>
    /// <returns>The committed snapshot.</returns>
    [Benchmark(Baseline = true)]
    public async Task<Table<int, (int Sequence, long Reading)>.Snapshot> FullImport()
    {
        await using var source = new MemoryStream(_input, false);
        var table = new Table<int, (int Sequence, long Reading)>(static row => row.Sequence);
        _ = await table.InsertParquetAsync(source, _limits, Project, CancellationToken.None);
        return table.Current;
    }

    /// <summary>Decodes only the requested identifiers before mapping the same rows.</summary>
    /// <returns>The committed snapshot.</returns>
    [Benchmark]
    public async Task<Table<int, (int Sequence, long Reading)>.Snapshot> ProjectedImport()
    {
        await using var source = new MemoryStream(_input, false);
        var table = new Table<int, (int Sequence, long Reading)>(static row => row.Sequence);
        _ = await table.InsertParquetByFieldIdAsync(source, _projection, _limits, Project, CancellationToken.None);
        return table.Current;
    }

    /// <summary>Maps the selected sensor fields into a typed row.</summary>
    /// <param name="row">Decoded sensor record.</param>
    /// <returns>Sensor sequence and value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static (int Sequence, long Reading) Project(IReadOnlyDictionary<string, object?> row) => ((int)row[Sequence]!, (long)row[Reading]!);
}
