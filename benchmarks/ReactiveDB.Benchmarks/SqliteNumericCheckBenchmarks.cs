// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures numeric CHECK translation independently of catalog and row loading.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Translations = {Repetitions}")]
public class SqliteNumericCheckBenchmarks
{
    /// <summary>Scalar predicate tokens.</summary>
    private readonly string[] _integer = ["value", ">", "=", "0"];

    /// <summary>Range tokens.</summary>
    private readonly string[] _range = ["value", "BETWEEN", "lower", "AND", "upper"];

    /// <summary>Fractional threshold tokens.</summary>
    private readonly string[] _fraction = ["fraction", ">", "=", "0.5"];

    /// <summary>Bound source table.</summary>
    private SqliteTableInfo _table = null!;

    /// <summary>Observed source types.</summary>
    private SqliteStorageProfile[] _profiles = [];

    /// <summary>Gets or sets translations performed per invocation.</summary>
    [Params(1, 1000)]
    public int Repetitions { get; set; }

    /// <summary>Prepares metadata and verifies exact output before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _table = SqliteTableInfo.Parse("CREATE TABLE numeric_checks (value INTEGER, lower INTEGER, upper INTEGER, fraction REAL)");
        _profiles = new SqliteStorageProfile[_table.Columns.Count];
        Verify(_integer, "CHECK (\"value\" >= 0)");
        Verify(_range, "CHECK (\"value\" BETWEEN \"lower\" AND \"upper\")");
        Verify(_fraction, "CHECK (\"fraction\" >= 0.5)");
    }

    /// <summary>Translates an integer comparison against a literal.</summary>
    /// <returns>Total translated characters.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    [Benchmark(Baseline = true)]
    public int IntegerLiteral() => Translate(_integer);

    /// <summary>Translates a range bounded by other numeric columns.</summary>
    /// <returns>Total translated characters.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public int CrossColumnRange() => Translate(_range);

    /// <summary>Translates a REAL comparison against a fractional literal.</summary>
    /// <returns>Total translated characters.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public int RealFraction() => Translate(_fraction);

    /// <summary>Measures independent predicate bindings.</summary>
    /// <param name="tokens">Source tokens.</param>
    /// <returns>Total length of translated SQL.</returns>
    private int Translate(string[] tokens)
    {
        var length = 0;
        for (var i = 0; i < Repetitions; i++)
        {
            length += new SqliteImportCheck(tokens, _table, _profiles).Translate()!.Length;
        }

        return length;
    }

    /// <summary>Checks canonical SQL before running the benchmark.</summary>
    /// <param name="tokens">Source tokens.</param>
    /// <param name="expected">Canonical result.</param>
    /// <exception cref="InvalidOperationException">Unexpected translation.</exception>
    private void Verify(string[] tokens, string expected)
    {
        var actual = new SqliteImportCheck(tokens, _table, _profiles).Translate();
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Unexpected numeric CHECK translation: {actual ?? "<null>"}; expected {expected}.");
        }
    }
}
