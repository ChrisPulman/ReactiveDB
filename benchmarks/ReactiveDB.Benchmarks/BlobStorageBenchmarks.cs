// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures projection of mutable mapped bytes into immutable SQL values.</summary>
[MemoryDiagnoser]
public class BlobStorageBenchmarks
{
    /// <summary>Bytes per row.</summary>
    private const int Width = 256;

    /// <summary>Number of source rows.</summary>
    private const int Rows = 1024;

    /// <summary>Input buffer reused across source rows.</summary>
    private static readonly byte[] Input = new byte[Width];

    /// <summary>Reads a mapped byte buffer.</summary>
    private static readonly Dictionary<string, Func<int, object?>> Columns = new() { ["payload"] = static _ => Input };

    /// <summary>Converts each row to an owned binary value.</summary>
    /// <returns>Number of projected values.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Copy() => Enumerable.Range(0, Rows).ToAsyncEnumerable()
        .QuerySql("SELECT payload::BLOB AS value FROM data", Columns, CancellationToken.None).CountAsync();
}
