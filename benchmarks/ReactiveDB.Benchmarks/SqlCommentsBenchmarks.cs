// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested comment processing.</summary>
[MemoryDiagnoser]
public class SqlCommentsBenchmarks
{
    /// <summary>Projection used to measure long statements.</summary>
    private const string LongProjectionSql = """
        SELECT
        0 AS c0, 1 AS c1, 2 AS c2, 3 AS c3, 4 AS c4, 5 AS c5, 6 AS c6, 7 AS c7,
        8 AS c8, 9 AS c9, 10 AS c10, 11 AS c11, 12 AS c12, 13 AS c13, 14 AS c14, 15 AS c15,
        16 AS c16, 17 AS c17, 18 AS c18, 19 AS c19, 20 AS c20, 21 AS c21, 22 AS c22, 23 AS c23,
        24 AS c24, 25 AS c25, 26 AS c26, 27 AS c27, 28 AS c28, 29 AS c29, 30 AS c30, 31 AS c31,
        32 AS c32, 33 AS c33, 34 AS c34, 35 AS c35, 36 AS c36, 37 AS c37, 38 AS c38, 39 AS c39,
        40 AS c40, 41 AS c41, 42 AS c42, 43 AS c43, 44 AS c44, 45 AS c45, 46 AS c46, 47 AS c47,
        48 AS c48, 49 AS c49, 50 AS c50, 51 AS c51, 52 AS c52, 53 AS c53, 54 AS c54, 55 AS c55,
        56 AS c56, 57 AS c57, 58 AS c58, 59 AS c59, 60 AS c60, 61 AS c61, 62 AS c62, 63 AS c63,
        64 AS c64, 65 AS c65, 66 AS c66, 67 AS c67, 68 AS c68, 69 AS c69, 70 AS c70, 71 AS c71,
        72 AS c72, 73 AS c73, 74 AS c74, 75 AS c75, 76 AS c76, 77 AS c77, 78 AS c78, 79 AS c79,
        80 AS c80, 81 AS c81, 82 AS c82, 83 AS c83, 84 AS c84, 85 AS c85, 86 AS c86, 87 AS c87,
        88 AS c88, 89 AS c89, 90 AS c90, 91 AS c91, 92 AS c92, 93 AS c93, 94 AS c94, 95 AS c95,
        96 AS c96, 97 AS c97, 98 AS c98, 99 AS c99, 100 AS c100, 101 AS c101, 102 AS c102, 103 AS c103,
        104 AS c104, 105 AS c105, 106 AS c106, 107 AS c107, 108 AS c108, 109 AS c109, 110 AS c110, 111 AS c111,
        112 AS c112, 113 AS c113, 114 AS c114, 115 AS c115, 116 AS c116, 117 AS c117, 118 AS c118, 119 AS c119,
        120 AS c120, 121 AS c121, 122 AS c122, 123 AS c123, 124 AS c124, 125 AS c125, 126 AS c126, 127 AS c127
        """;

    /// <summary>Materializes a plain scalar query.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Plain() =>
        new Database().Current.QuerySql("SELECT 42 AS value", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Materializes a long projection.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> LongProjection() =>
        new Database().Current.QuerySql(LongProjectionSql, CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Materializes a query containing arithmetic operators.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Arithmetic() =>
        new Database().Current.QuerySql("SELECT 100 / 2 - 42 AS value", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Materializes a commented scalar query.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Comments() =>
        new Database().Current.QuerySql("/* outer /* inner */ */ SELECT '--/* literal */' AS value -- tail", CancellationToken.None).ToArrayAsync().AsTask();
}
