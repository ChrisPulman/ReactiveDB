// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL budget capture and exact BIGNUM result checks.</summary>
[System.Diagnostics.DebuggerDisplay("Digits = {Digits}")]
[MemoryDiagnoser]
public class BigLimitBenchmarks
{
    /// <summary>Database retained across executions.</summary>
    private readonly Database _database = new();

    /// <summary>Gets or sets the session budget, or zero for the default.</summary>
    [Params(0, 8, 64)]
    public int Digits { get; set; }

    /// <summary>Sets the requested budget and verifies the exact sum.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The SQL reduction returned a different sum.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var statement = Digits == 0 ? "RESET bignum_max_digits" : $"SET bignum_max_digits = {Digits}";
        _ = await _database.ExecuteSqlAsync(statement, CancellationToken.None);
        const int count = 4096;
        const int expected = count * (count - 1) / 2;
        var row = await SumAsync();
        if (row["total"] is not BigInteger total || total != expected)
        {
            throw new InvalidOperationException("Unexpected BIGNUM sum.");
        }
    }

    /// <summary>Converts and reduces the same range for each budget.</summary>
    /// <returns>Single aggregate row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> SumAsync() =>
        _database.Current.QuerySql("SELECT sum(i::BIGNUM) AS total FROM range(4096) t(i)", CancellationToken.None).SingleAsync();
}
