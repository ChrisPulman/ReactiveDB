// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares spatial reads from typed and WKT variant payloads.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Geometry variant reads")]
public class GeometryVariantBenchmarks
{
    /// <summary>Database with equivalent point representations.</summary>
    private readonly Database _database = new();

    /// <summary>Constructs both inputs and verifies the result before timing.</summary>
    /// <returns>Fixture completion.</returns>
    /// <exception cref="InvalidOperationException">A coordinate aggregate was incorrect.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const string total = "total";
        const decimal expected = -1024M;
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("LOAD spatial", token);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE points (wkt VARIANT, shape VARIANT)", token);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO points SELECT 'POINT (-1 2)', CAST('POINT (-1 2)' AS GEOMETRY) FROM range(1024) r(i)",
            token);
        var text = await TextAsync();
        var typed = await GeometryAsync();
        if (Convert.ToDecimal(text[total], CultureInfo.InvariantCulture) != expected
            || !Equals(text[total], typed[total]))
        {
            throw new InvalidOperationException($"Unexpected geometry variant aggregate {text[total]} or {typed[total]}.");
        }
    }

    /// <summary>Parses WKT on each spatial read.</summary>
    /// <returns>Sum of all horizontal ordinates.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> TextAsync() =>
        _database.Current.QuerySql("SELECT SUM(ST_X(CAST(wkt AS GEOMETRY))) AS total FROM points", CancellationToken.None).SingleAsync();

    /// <summary>Reads the same coordinates directly from geometry carriers.</summary>
    /// <returns>Sum of all horizontal ordinates.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> GeometryAsync() =>
        _database.Current.QuerySql("SELECT SUM(ST_X(CAST(shape AS GEOMETRY))) AS total FROM points", CancellationToken.None).SingleAsync();
}
