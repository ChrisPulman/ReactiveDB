// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures schema handling for repeated nested Avro records.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Avro schema, named references={NamedReferences}")]
public class AvroSchemaBenchmarks
{
    /// <summary>The input row count.</summary>
    private const int RowCount = 2048;

    /// <summary>The input rows.</summary>
    private readonly IReadOnlyDictionary<string, object?>[] _rows = CreateRows();

    /// <summary>The encoded fixture.</summary>
    private byte[] _container = [];

    /// <summary>The selected schema.</summary>
    private string _schema = string.Empty;

    /// <summary>Gets or sets whether repeated nested records use named references.</summary>
    [Params(true, false)]
    public bool NamedReferences { get; set; }

    /// <summary>Creates and validates the read fixture before measurement.</summary>
    /// <returns>The setup operation.</returns>
    /// <exception cref="InvalidDataException">The fixture differs from its input.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const int fieldCount = 8;
        var fields = new string[fieldCount];
        for (var index = 0; index < fields.Length; index++)
        {
            var name = NamedReferences ? "Nested" : $"Nested{index}";
            var nested = $$"""
                {"type":"record","name":"{{name}}","fields":[{"name":"value","type":"long"},{"name":"label","type":"string"}]}
                """;
            var type = NamedReferences && index != 0 ? "\"Nested\"" : nested;
            fields[index] = $$"""{"name":"item{{index}}","type":{{type}}}""";
        }

        var joinedFields = string.Join(",", fields);
        _schema = $$"""{"type":"record","name":"Root","fields":[{{joinedFields}}]}""";
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, _schema, Rows(), false, RowCount, CancellationToken.None).ConfigureAwait(false);
        _container = stream.ToArray();
        stream.Position = 0;
        var rowIndex = 0;
        await foreach (var row in AvroFile.ReadAsync(stream, CancellationToken.None).ConfigureAwait(false))
        {
            if (rowIndex >= RowCount || row.Count != fieldCount)
            {
                throw new InvalidDataException("Unexpected nested record shape or count.");
            }

            ValidateRow(row, rowIndex);

            rowIndex++;
        }

        if (rowIndex != RowCount)
        {
            throw new InvalidDataException("Nested record count did not round trip.");
        }
    }

    /// <summary>Writes all rows including schema processing.</summary>
    /// <returns>The encoded container length.</returns>
    [Benchmark]
    public async Task<long> Write()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, _schema, Rows(), false, RowCount, CancellationToken.None).ConfigureAwait(false);
        return stream.Length;
    }

    /// <summary>Reads all rows including schema processing.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> Read()
    {
        await using var stream = new MemoryStream(_container, writable: false);
        var count = 0;
        await foreach (var row in AvroFile.ReadAsync(stream, CancellationToken.None).ConfigureAwait(false))
        {
            count++;
        }

        return count;
    }

    /// <summary>Validates the nested fields.</summary>
    /// <param name="row">The decoded row.</param>
    /// <param name="rowIndex">The expected index.</param>
    /// <exception cref="InvalidDataException">A field differs.</exception>
    private static void ValidateRow(IReadOnlyDictionary<string, object?> row, int rowIndex)
    {
        const int fieldCount = 8;
        for (var field = 0; field < fieldCount; field++)
        {
            if (!row.TryGetValue($"item{field}", out var value)
                || value is not IReadOnlyDictionary<string, object?> nested || nested.Count != 2
                || !nested.TryGetValue("value", out var number) || !Equals(number, (long)rowIndex + field)
                || !nested.TryGetValue("label", out var label) || !Equals(label, $"label-{field}"))
            {
                throw new InvalidDataException("Nested record did not round trip.");
            }
        }
    }

    /// <summary>Creates input rows.</summary>
    /// <returns>The rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] CreateRows()
    {
        const int fieldCount = 8;
        var rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var field = 0; field < fieldCount; field++)
            {
                row[$"item{field}"] = new Dictionary<string, object?>(StringComparer.Ordinal)
                { ["value"] = (long)index + field, ["label"] = $"label-{field}" };
            }

            rows[index] = row;
        }

        return rows;
    }

    /// <summary>Enumerates input rows.</summary>
    /// <returns>The rows.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var row in _rows)
        {
            yield return row;
        }
    }
}
