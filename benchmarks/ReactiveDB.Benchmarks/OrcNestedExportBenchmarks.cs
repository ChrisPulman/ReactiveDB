// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ORC exports of nested telemetry with different stripe sizes.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nested ORC export stripe rows={StripeRows}")]
public class OrcNestedExportBenchmarks
{
    /// <summary>Number of telemetry records exported per operation.</summary>
    private const int RowCount = 8192;

    /// <summary>Schema for a list of telemetry structures with a map and a union.</summary>
    private static readonly OrcColumn[] Columns =
    [
        new("id", OrcColumnKind.Long),
        new("samples", OrcColumnKind.List)
        {
            Children =
            [
                new("sample", OrcColumnKind.Struct)
                {
                    Children =
                    [
                        new("sensor", OrcColumnKind.String),
                        new("reading", OrcColumnKind.Double),
                        new("tags", OrcColumnKind.Map) { Children = [new("key", OrcColumnKind.String), new("value", OrcColumnKind.String)] },
                        new("status", OrcColumnKind.Union) { Children = [new("code", OrcColumnKind.Int), new("message", OrcColumnKind.String)] },
                    ],
                },
            ],
        },
    ];

    /// <summary>Prepared source records reused across invocations.</summary>
    private object?[][] _rows = [];

    /// <summary>Gets or sets the maximum number of records in each stripe.</summary>
    [Params(256, 4096)]
    public int StripeRows { get; set; }

    /// <summary>Creates the fixture and validates metadata and every decoded value before timing.</summary>
    /// <returns>The asynchronous setup operation.</returns>
    /// <exception cref="InvalidOperationException">The exported fixture does not round-trip.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _rows = new object?[RowCount][];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = [(long)index, CreateSamples(index)];
        }

        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, Columns, Rows(), StripeRows, CancellationToken.None).ConfigureAwait(false);
        var metadata = OrcFile.ReadMetadata(output.GetBuffer().AsSpan(0, checked((int)output.Length)));
        if (metadata.RowCount != RowCount || metadata.Stripes.Count != RowCount / StripeRows)
        {
            throw new InvalidOperationException("Unexpected nested ORC export metadata.");
        }

        output.Position = 0;
        var count = 0;
        await foreach (var row in OrcFile.ReadAsync(output, CancellationToken.None).ConfigureAwait(false))
        {
            if (count >= RowCount || row.Count != Columns.Length || !Equals(row["id"], _rows[count][0]) || !SameValue(_rows[count][1], row["samples"]))
            {
                throw new InvalidOperationException("Unexpected nested ORC telemetry payload.");
            }

            count++;
        }

        if (count != RowCount)
        {
            throw new InvalidOperationException("Unexpected nested ORC telemetry row count.");
        }
    }

    /// <summary>Writes the complete nested fixture to a fresh memory stream.</summary>
    /// <returns>The encoded container length.</returns>
    [Benchmark]
    public async Task<long> Export()
    {
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, Columns, Rows(), StripeRows, CancellationToken.None).ConfigureAwait(false);
        return output.Length;
    }

    /// <summary>Creates one telemetry sample list including null and empty cases.</summary>
    /// <param name="index">Source row index.</param>
    /// <returns>The prepared list.</returns>
    private static object?[]? CreateSamples(int index)
    {
        const int sensors = 16;
        const int emptyPeriod = 17;
        const int nullPeriod = 19;
        const int alternating = 2;
        const double scale = 8D;
        if (index % nullPeriod == 0)
        {
            return null;
        }

        if (index % emptyPeriod == 0)
        {
            return [];
        }

        return
        [
            new Dictionary<string, object?>
            {
                ["sensor"] = $"sensor-{index % sensors}",
                ["reading"] = index / scale,
                ["tags"] = new Dictionary<object, object?> { ["site"] = "north", ["unit"] = "celsius" },
                ["status"] = index % alternating == 0 ? new OrcUnion(0, index) : new OrcUnion(1, "ready"),
            },
            null,
        ];
    }

    /// <summary>Compares the exact nested reader shapes and their values.</summary>
    /// <param name="expected">Source value.</param>
    /// <param name="actual">Decoded value.</param>
    /// <returns>Whether both nested values match.</returns>
    private static bool SameValue(object? expected, object? actual)
    {
        if (expected is object?[] source)
        {
            return actual is object?[] result && SameArray(source, result);
        }

        if (expected is Dictionary<string, object?> fields)
        {
            return actual is Dictionary<string, object?> result && SameDictionary(fields, result);
        }

        if (expected is Dictionary<object, object?> entries)
        {
            return actual is Dictionary<object, object?> result && SameDictionary(entries, result);
        }

        return expected is OrcUnion union
            ? actual is OrcUnion decoded && union.Tag == decoded.Tag && SameValue(union.Value, decoded.Value)
            : Equals(expected, actual);
    }

    /// <summary>Compares list elements recursively.</summary>
    /// <param name="source">Expected values.</param>
    /// <param name="result">Decoded values.</param>
    /// <returns>Whether the arrays match.</returns>
    private static bool SameArray(object?[] source, object?[] result)
    {
        if (source.Length != result.Length)
        {
            return false;
        }

        for (var index = 0; index < source.Length; index++)
        {
            if (!SameValue(source[index], result[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares structure fields or map entries recursively.</summary>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="source">Expected entries.</param>
    /// <param name="result">Decoded entries.</param>
    /// <returns>Whether the dictionaries match.</returns>
    private static bool SameDictionary<TKey>(Dictionary<TKey, object?> source, Dictionary<TKey, object?> result)
        where TKey : notnull
    {
        if (source.Count != result.Count)
        {
            return false;
        }

        foreach (var entry in source)
        {
            if (!result.TryGetValue(entry.Key, out var value) || !SameValue(entry.Value, value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Enumerates the prepared records for each export.</summary>
    /// <returns>The source telemetry records.</returns>
    private async IAsyncEnumerable<object?[]> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var row in _rows)
        {
            yield return row;
        }
    }
}
