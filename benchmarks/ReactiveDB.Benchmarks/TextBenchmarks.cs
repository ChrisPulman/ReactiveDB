// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL integer conversion over mixed text without timing input formatting.</summary>
[MemoryDiagnoser]
public class TextBenchmarks
{
    /// <summary>Number of text inputs per scan.</summary>
    private const int RowCount = 10_000;

    /// <summary>Column bindings shared by all scans.</summary>
    private static readonly Dictionary<string, Func<string, object?>> Columns = new() { ["value"] = static value => value };

    /// <summary>Reusable rows including one malformed field per ten inputs.</summary>
    private static readonly IAsyncEnumerable<string> Rows = CreateRows();

    /// <summary>Converts each field and sums the valid results.</summary>
    /// <returns>Aggregate result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> MixedText() =>
        Rows.QuerySql("SELECT COUNT(*) AS total FROM inputs WHERE contains(value, '1')", Columns).SingleAsync();

    /// <summary>Prepares the same text for each benchmark.</summary>
    /// <returns>Repeatable asynchronous input.</returns>
    private static IAsyncEnumerable<string> CreateRows()
    {
        const int interval = 10;
        var rows = new string[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = index % interval == 0 ? "missing" : index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return rows.ToAsyncEnumerable();
    }
}
