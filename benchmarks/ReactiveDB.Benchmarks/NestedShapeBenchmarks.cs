// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures execution of bound nested conversions with valid and invalid source shapes.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Nested shape conversion benchmarks")]
public class NestedShapeBenchmarks
{
    /// <summary>Result column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Expected converted map value.</summary>
    private const int ExpectedValue = 2;

    /// <summary>Bound valid conversion execution.</summary>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> _valid = null!;

    /// <summary>Bound tolerant conversion execution.</summary>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> _tolerant = null!;

    /// <summary>Bound strict conversion execution.</summary>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> _strict = null!;

    /// <summary>Binds all queries and executes each path to validate the fixture.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A conversion produces an unexpected result.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var snapshot = new Database().Current;
        _valid = snapshot.QuerySql("SELECT MAP_EXTRACT_VALUE((CAST([MAP(['1'], ['2'])] AS MAP(INTEGER, INTEGER)[1]))[1], 1) AS value", CancellationToken.None);
        _tolerant = snapshot.QuerySql("SELECT TRY_CAST([42] AS MAP(INTEGER, INTEGER)[1]) AS value", CancellationToken.None);
        _strict = snapshot.QuerySql("SELECT CAST([42] AS MAP(INTEGER, INTEGER)[1]) AS value", CancellationToken.None);
        if (!Equals(await Valid(), ExpectedValue) || await WrongShapeTolerant() is not null || !await WrongShapeStrict())
        {
            throw new InvalidOperationException("Unexpected nested shape conversion result.");
        }
    }

    /// <summary>Executes a valid fixed-array map conversion and extracts its scalar result.</summary>
    /// <returns>Converted scalar.</returns>
    [Benchmark(Baseline = true)]
    public async Task<object?> Valid() => (await _valid.SingleAsync())[ValueColumn];

    /// <summary>Executes tolerant conversion with a scalar in place of a map.</summary>
    /// <returns>Null for the rejected shape.</returns>
    [Benchmark]
    public async Task<object?> WrongShapeTolerant() => (await _tolerant.SingleAsync())[ValueColumn];

    /// <summary>Executes strict conversion and observes its expected shape rejection.</summary>
    /// <returns>Whether execution rejected the shape.</returns>
    [Benchmark]
    public async Task<bool> WrongShapeStrict()
    {
        try
        {
            _ = await _strict.SingleAsync();
            return false;
        }
        catch (FormatException error) when (error.Message == "Cannot convert nested value at $[1]. Expected a map.")
        {
            return true;
        }
    }
}
