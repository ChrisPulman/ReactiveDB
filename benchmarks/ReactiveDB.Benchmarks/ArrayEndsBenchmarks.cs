// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures list end operations.</summary>
[MemoryDiagnoser]
public class ArrayEndsBenchmarks
{
    /// <summary>Input length.</summary>
    private const int Size = 1024;

    /// <summary>Input reused across invocations.</summary>
    private static readonly int[] Items = new int[Size];

    /// <summary>Mapped list input.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["items"] = static _ => Items };

    /// <summary>Copies all but the first element.</summary>
    /// <returns>Projected row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> PopFront() =>
        Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql("SELECT array_pop_front(items) AS result FROM data", Columns, CancellationToken.None).SingleAsync();
}
