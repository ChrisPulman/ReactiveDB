// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares grouped bitwise XOR over wide integer types.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Wide integer bitwise XOR")]
public class WideBitBenchmarks
{
    /// <summary>The exclusive end of the common input range.</summary>
    private const int InputCount = 4095;

    /// <summary>The result column alias.</summary>
    private const string ResultColumn = "v";

    /// <summary>Runs the wide integer queries once and checks their results against the same reference reduction.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A query returns an unexpected result.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var expected = 0;
        for (var value = 0; value < InputCount; value++)
        {
            expected ^= value;
        }

        var expectedText = expected.ToString(CultureInfo.InvariantCulture);
        foreach (var result in new[] { await HugeInt(), await UHugeInt(), await BigNum() })
        {
            if (!result.TryGetValue(ResultColumn, out var value)
                || !string.Equals(Convert.ToString(value, CultureInfo.InvariantCulture), expectedText, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Wide integer XOR result does not match the reference reduction.");
            }
        }
    }

    /// <summary>Reduces values cast to HUGEINT.</summary>
    /// <returns>The result row.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> HugeInt() => GroupAsync("HUGEINT");

    /// <summary>Reduces values cast to UHUGEINT.</summary>
    /// <returns>The result row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> UHugeInt() => GroupAsync("UHUGEINT");

    /// <summary>Reduces values cast to BIGNUM.</summary>
    /// <returns>The result row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> BigNum() => GroupAsync("BIGNUM");

    /// <summary>Executes a grouped XOR over the common range.</summary>
    /// <param name="type">SQL integer type to use for the input values.</param>
    /// <returns>The result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>> GroupAsync(string type) =>
        new Database().Current.QuerySql($"SELECT BIT_XOR(CAST(i AS {type})) AS {ResultColumn} FROM range({InputCount}) t(i)", CancellationToken.None).SingleAsync();
}
