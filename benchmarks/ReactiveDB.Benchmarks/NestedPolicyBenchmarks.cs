// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures successful nested conversion and a scalar conversion control.</summary>
[MemoryDiagnoser]
public class NestedPolicyBenchmarks
{
    /// <summary>Query exercising nested field and list conversion.</summary>
    private const string CompositeSql = "SELECT CAST(struct_pack(samples := nested_value) AS STRUCT(samples BIGINT[][])) AS value FROM data";

    /// <summary>Result column.</summary>
    private const string Result = "value";

    /// <summary>Input with two levels of lists.</summary>
    private static readonly string[][] NestedValue = [["1", "2"], ["3", "4"]];

    /// <summary>Text input selectors shared across runs.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["nested_value"] = static _ => NestedValue, ["scalar_value"] = static _ => "1" };

    /// <summary>Repeated telemetry inputs.</summary>
    private static readonly IAsyncEnumerable<int> Rows = Enumerable.Range(0, 1024).ToAsyncEnumerable();

    /// <summary>Verifies actual conversions before measuring the successful path.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Conversion produced unexpected results.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        var composite = await Rows.QuerySql(CompositeSql, Columns).FirstAsync();
        var scalar = await Rows.QuerySql("SELECT CAST(scalar_value AS BIGINT) AS value FROM data", Columns).FirstAsync();
        var nested = await Rows.QuerySql("SELECT CAST(nested_value AS BIGINT[][]) AS value FROM data", Columns).FirstAsync();
        if (scalar[Result] is not 1L || !Valid(nested[Result])
            || composite[Result] is not IReadOnlyDictionary<string, object?> fields || !Valid(fields["samples"]))
        {
            throw new InvalidOperationException("Unexpected conversion result.");
        }

        static bool Valid(object? input) =>
            input is IReadOnlyList<object?> outer && outer.Count == NestedValue.Length
            && outer[0] is IReadOnlyList<object?> inner && inner[0] is 1L;
    }

    /// <summary>Converts scalar text on the successful path.</summary>
    /// <returns>Number of converted rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Scalar() => Rows.QuerySql("SELECT CAST(scalar_value AS BIGINT) AS value FROM data", Columns).CountAsync();

    /// <summary>Converts a structure containing two levels of lists.</summary>
    /// <returns>Number of converted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Composite() => Rows.QuerySql(CompositeSql, Columns).CountAsync();

    /// <summary>Converts text in nested lists on the successful path.</summary>
    /// <returns>Number of converted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Nested() => Rows.QuerySql("SELECT CAST(nested_value AS BIGINT[][]) AS value FROM data", Columns).CountAsync();
}
