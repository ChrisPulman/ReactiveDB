// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized nested row reconstruction.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Nested row reconstruction")]
public class ParquetNestedRowsBenchmarks
{
    /// <summary>Repeated identifier and sample count.</summary>
    private const int Two = 2;

    /// <summary>Reconstructs a repeated physical column.</summary>
    /// <returns>The fully materialized row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImmutableArray<IReadOnlyDictionary<string, object?>> Reconstruct() => ParquetNestedRows.Create(
        [new("r", [], 0, null, null, 0, 1, null, null, null, null, null), new("x", ["x"], 1, 1, null, Two, 0, null, null, null, null, null)],
        [new([0, 1], [1, 1], [1, Two])],
        1,
        default);

    /// <summary>Reconstructs an ordered key list from a MAP without values.</summary>
    /// <returns>The materialized row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImmutableArray<IReadOnlyDictionary<string, object?>> KeyOnlyMap() => ParquetNestedRows.Create(Map(false), [new([0, 1], [1, 1], ["b", "a"])], 1, default);

    /// <summary>Reconstructs a declared MAP whose values are all null.</summary>
    /// <returns>The materialized row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImmutableArray<IReadOnlyDictionary<string, object?>> NullValueMap() => ParquetNestedRows.Create(
        Map(true),
        [new([0, 1], [1, 1], ["b", "a"]), new([0, 1], [1, 1], [null, null])],
        1,
        default);

    /// <summary>Builds a MAP fixture with an optional value declaration.</summary>
    /// <param name="hasValue">Whether the value field exists.</param>
    /// <returns>The fixture schema.</returns>
    private static List<ParquetSchemaRow> Map(bool hasValue)
    {
        const string entries = "entries";
        List<ParquetSchemaRow> schema =
        [
            new("r", [], 0, null, null, 0, 1, null, null, null, null, null),
            new("m", ["m"], 1, null, null, 0, 1, null, null, null, Two, null),
            new(entries, ["m", entries], Two, null, null, Two, hasValue ? Two : 1, null, null, null, null, null),
            new("k", ["m", entries, "k"], Two + 1, 1, null, 0, 0, null, null, null, null, null),
        ];
        if (hasValue)
        {
            schema.Add(new("v", ["m", entries, "v"], Two + 1, 1, null, 1, 0, null, null, null, null, null));
        }

        return schema;
    }
}
