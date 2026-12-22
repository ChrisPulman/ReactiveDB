// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQLite import declaration planning for CHECK expressions.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQLite CHECK planning")]
public class SqliteCheckBenchmarks
{
    /// <summary>Column storage profiles shared by the equivalent schemas.</summary>
    private readonly SqliteStorageProfile[] _profiles = new SqliteStorageProfile[2];

    /// <summary>Selected tables available for foreign key resolution.</summary>
    private readonly Dictionary<string, SqliteImportPlan> _selected = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Plans a table without a CHECK constraint.</summary>
    /// <returns>Destination declaration.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Plain() => Plan("CREATE TABLE readings (id INTEGER, value INTEGER)");

    /// <summary>Plans a table with a range CHECK constraint.</summary>
    /// <returns>Destination declaration.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Range() => Plan("CREATE TABLE readings (id INTEGER, value INTEGER CHECK (value >= 0 AND value <= 100))");

    /// <summary>Plans a table with a membership CHECK constraint.</summary>
    /// <returns>Destination declaration.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string In() => Plan("CREATE TABLE readings (id INTEGER, value INTEGER CHECK (value IN (1, 2, 3)))");

    /// <summary>Plans a table with a CHECK expression containing an unsupported function.</summary>
    /// <returns>Destination declaration.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string UnsupportedFunction() => Plan("CREATE TABLE readings (id INTEGER, value INTEGER CHECK (abs(value) > 0))");

    /// <summary>Parses a source declaration and creates the destination declaration.</summary>
    /// <param name="sql">SQLite table definition.</param>
    /// <returns>Destination declaration.</returns>
    private string Plan(string sql)
    {
        var entry = new SqliteSchemaEntry("table", "readings", "readings", 1, sql);
        var plan = new SqliteImportPlan(entry);
        return plan.Declaration(_profiles, _selected);
    }
}
