// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures the embedded time zone catalog scan and SQL projection.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Time zone catalog benchmarks")]
public class TimezoneNamesBenchmarks
{
    /// <summary>Reusable database snapshot.</summary>
    private readonly Database _database = new();

    /// <summary>Scans every zone and alias with active display metadata.</summary>
    /// <returns>Catalog rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Scan() =>
        _database.Current.QuerySql("SELECT * FROM pg_timezone_names()", CancellationToken.None).ToArrayAsync();

    /// <summary>Projects a filtered zone through the SQL pipeline.</summary>
    /// <returns>Matching catalog rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Filter() =>
        _database.Current.QuerySql("SELECT abbrev, utc_offset, is_dst FROM pg_timezone_names() WHERE name = 'America/New_York'", CancellationToken.None).ToArrayAsync();
}
