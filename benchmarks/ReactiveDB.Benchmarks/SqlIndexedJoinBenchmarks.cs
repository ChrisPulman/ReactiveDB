// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares general and SQL indexed joins over prepared boxed integer keys.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL indexed join")]
public class SqlIndexedJoinBenchmarks
{
    /// <summary>Identical SQL equality semantics for both implementations.</summary>
    private readonly SqlJoinKeys _comparer = new([], false);

    /// <summary>Prepared boxed left keys.</summary>
    private object[] _left = [];

    /// <summary>Prepared right rows containing boxed keys.</summary>
    private Row[] _right = [];

    /// <summary>Gets or sets the number of rows per input.</summary>
    [Params(1024, 16_384)]
    public int Size { get; set; }

    /// <summary>Gets or sets the number of occurrences of each key.</summary>
    [Params(1, 4)]
    public int Duplicates { get; set; }

    /// <summary>Prepares all input rows and boxes keys outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _left = new object[Size];
        _right = new Row[Size];
        for (var index = 0; index < Size; index++)
        {
            _left[index] = index / Duplicates;
            _right[index] = new Dictionary<string, object?> { ["key"] = index / Duplicates };
        }
    }

    /// <summary>Builds and drains the general hash join.</summary>
    /// <returns>The number of emitted pairs.</returns>
    [Benchmark(Baseline = true)]
    public async ValueTask<long> OuterHashJoin()
    {
        Func<object, Row, SqlJoinPair> project = static (left, right) => new(left, right);
        var pairs = _left.ToAsyncEnumerable().OuterHashJoin(
            _right.ToAsyncEnumerable(),
            static left => left,
            static right => right["key"]!,
            (project, null, null),
            _comparer,
            CancellationToken.None);
        return await Count(pairs).ConfigureAwait(false);
    }

    /// <summary>Builds and drains the SQL indexed inner join.</summary>
    /// <returns>The number of emitted pairs.</returns>
    [Benchmark]
    public async ValueTask<long> IndexedJoin()
    {
        var pairs = SqlIndexedJoin.Execute(
            _left.ToAsyncEnumerable(),
            _right.ToAsyncEnumerable(),
            static left => left,
            static right => right["key"]!,
            "INNER",
            _comparer,
            CancellationToken.None);
        return await Count(pairs).ConfigureAwait(false);
    }

    /// <summary>Consumes every pair without retaining output rows.</summary>
    /// <param name="pairs">Join output.</param>
    /// <returns>The number of emitted pairs.</returns>
    private static async ValueTask<long> Count(IAsyncEnumerable<SqlJoinPair> pairs)
    {
        long count = 0;
        await foreach (var pair in pairs.ConfigureAwait(false))
        {
            count++;
        }

        return count;
    }
}
