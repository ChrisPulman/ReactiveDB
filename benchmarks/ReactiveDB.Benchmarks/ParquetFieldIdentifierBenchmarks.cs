// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares identifier binding with ordinary reads of identical Parquet data.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rows = {RowCount}, extra columns = {ExtraColumns}")]
public class ParquetFieldIdentifierBenchmarks
{
    /// <summary>Selected value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Payload string width.</summary>
    private const int PayloadLength = 256;

    /// <summary>Stable selected field identifier.</summary>
    private const int ValueIdentifier = 7;

    /// <summary>Stable identifier projection.</summary>
    private readonly Dictionary<string, int> _projection = new() { [ValueColumn] = ValueIdentifier };

    /// <summary>Serialized shared input.</summary>
    private byte[] _data = [];

    /// <summary>Gets or sets the number of unselected payload columns.</summary>
    [Params(0, 16)]
    public int ExtraColumns { get; set; }

    /// <summary>Gets or sets the input row count.</summary>
    [Params(128, 4096)]
    public int RowCount { get; set; }

    /// <summary>Writes the fixture outside measured operations.</summary>
    /// <returns>Fixture preparation completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(
            Rows(),
            CreateSchema(),
            stream,
            new(),
            default);
        _data = stream.ToArray();
    }

    /// <summary>Reads and consumes values using their stored name.</summary>
    /// <returns>Sum of all values.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> OrdinaryRead()
    {
        await using var stream = new MemoryStream(_data, false);
        long sum = 0;
        await foreach (var row in Parquet.ReadAsync(stream, default))
        {
            sum += (int)row[ValueColumn]!;
        }

        return sum;
    }

    /// <summary>Reads and consumes the same values using the schema identifier.</summary>
    /// <returns>Sum of all values.</returns>
    [Benchmark]
    public async Task<long> IdentifierRead()
    {
        await using var stream = new MemoryStream(_data, false);
        long sum = 0;
        await foreach (var row in Parquet.ReadByFieldIdAsync(stream, _projection, default))
        {
            sum += (int)row[ValueColumn]!;
        }

        return sum;
    }

    /// <summary>Declares payload columns omitted by the identifier projection.</summary>
    /// <returns>Fixture schema.</returns>
    private List<ParquetField> CreateSchema()
    {
        var fields = new List<ParquetField> { ParquetField.Scalar(ValueColumn, typeof(int)).WithFieldId(ValueIdentifier) };
        for (var column = 0; column < ExtraColumns; column++)
        {
            fields.Add(ParquetField.Scalar($"payload{column}", typeof(string)));
        }

        return fields;
    }

    /// <summary>Produces deterministic fixture rows.</summary>
    /// <returns>Input rows.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        for (var index = 0; index < RowCount; index++)
        {
            var row = new Dictionary<string, object?> { [ValueColumn] = index };
            for (var column = 0; column < ExtraColumns; column++)
            {
                row.Add($"payload{column}", new string((char)('a' + column), PayloadLength));
            }

            yield return row;
        }
    }
}
