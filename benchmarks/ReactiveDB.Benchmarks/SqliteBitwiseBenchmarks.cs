// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares integer, text and blob inputs for the same SQLite telemetry channel calculation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite channel masks")]
public class SqliteBitwiseBenchmarks
{
    /// <summary>Input status word.</summary>
    private const long Flags = 42;

    /// <summary>Channel selected from bits one through four.</summary>
    private const long Expected = 5;

    /// <summary>Stored integer representation.</summary>
    private readonly SqliteLogicalRow _integer = new(1, [Flags]);

    /// <summary>Stored text representation.</summary>
    private readonly SqliteLogicalRow _text = new(1, ["42"]);

    /// <summary>Stored binary representation.</summary>
    private readonly SqliteLogicalRow _blob = new(1, ["42"u8.ToArray()]);

    /// <summary>Bound channel expression, reused for all input types.</summary>
    private readonly Func<SqliteLogicalRow, object?> _channel =
        SqliteGeneratedExpression.Bind("(flags >> 1) & 0xf", static _ => static row => row.Values[0]);

    /// <summary>Validates both the bit field and SQLite result storage class.</summary>
    /// <exception cref="InvalidOperationException">A conversion changed the channel number.</exception>
    [GlobalSetup]
    public void Verify()
    {
        if (IntegerChannel() is not Expected || TextChannel() is not Expected || BlobChannel() is not Expected)
        {
            throw new InvalidOperationException("Incorrect SQLite channel mask result.");
        }
    }

    /// <summary>Evaluates the bound expression over an integer field.</summary>
    /// <returns>The selected channel.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? IntegerChannel() => _channel(_integer);

    /// <summary>Evaluates the bound expression over a decimal string.</summary>
    /// <returns>The selected channel.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? TextChannel() => _channel(_text);

    /// <summary>Evaluates the bound expression over raw decimal bytes.</summary>
    /// <returns>The selected channel.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? BlobChannel() => _channel(_blob);
}
