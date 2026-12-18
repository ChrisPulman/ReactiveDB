// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures offset clock sort key materialization.</summary>
[MemoryDiagnoser]
public class TimeWithOffsetSqlBenchmarks
{
    /// <summary>Materializes an offset clock sort key.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Key() =>
        new Database().Current.QuerySql("SELECT timetz_byte_comparable(TIMETZ '18:18:16.21-07:00') AS key", CancellationToken.None).SingleAsync();
}
