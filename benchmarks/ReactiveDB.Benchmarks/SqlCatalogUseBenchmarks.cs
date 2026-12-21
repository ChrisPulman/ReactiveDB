// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares qualified and connection-selected catalog point queries.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Selected catalog point lookup")]
public class SqlCatalogUseBenchmarks : IAsyncDisposable
{
    /// <summary>Key selected by both queries.</summary>
    private const int ExpectedId = 42;

    /// <summary>Expected reading in the attached catalog.</summary>
    private const int ExpectedReading = 142;

    /// <summary>Explicitly qualified point lookup.</summary>
    private const string QualifiedQuery = "SELECT id, reading FROM archive.main.readings WHERE id = 42";

    /// <summary>Equivalent lookup in the selected catalog.</summary>
    private const string SelectedQuery = "SELECT id, reading FROM readings WHERE id = 42";

    /// <summary>Connection retaining the primary catalog selection.</summary>
    private DatabaseConnection _qualified = null!;

    /// <summary>Connection selecting the attached catalog once.</summary>
    private DatabaseConnection _selected = null!;

    /// <summary>Prepares shared data and verifies both queries resolve the attached row.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A point query returned an unexpected result.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var primary = new Database();
        var archive = new Database();
        _ = await primary.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER PRIMARY KEY, reading INTEGER)", CancellationToken.None);
        _ = await primary.ExecuteSqlAsync("INSERT INTO readings VALUES (42, -1)", CancellationToken.None);
        _ = await archive.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER PRIMARY KEY, reading INTEGER)", CancellationToken.None);
        _ = await archive.ExecuteSqlAsync("INSERT INTO readings SELECT i, i + 100 FROM range(256) t(i)", CancellationToken.None);
        _qualified = new(primary);
        _selected = new(primary);
        await _qualified.AttachAsync("archive", archive, true, CancellationToken.None);
        await _selected.AttachAsync("archive", archive, true, CancellationToken.None);
        _ = await _selected.ExecuteSqlAsync("USE archive", CancellationToken.None);
        Verify(await QualifiedAsync());
        Verify(await SelectedAsync());
    }

    /// <summary>Looks up a row using an explicit catalog and schema.</summary>
    /// <returns>Materialized point-query rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> QualifiedAsync() =>
        _qualified.QuerySql(QualifiedQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Looks up a row using the catalog selected during setup.</summary>
    /// <returns>Materialized point-query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> SelectedAsync() =>
        _selected.QuerySql(SelectedQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Releases both connections after measurement.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async ValueTask DisposeAsync()
    {
        await _qualified.DisposeAsync().ConfigureAwait(false);
        await _selected.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>Checks the result identifies the intended attached row.</summary>
    /// <param name="rows">Point-query rows.</param>
    /// <exception cref="InvalidOperationException">The result differs from the fixture.</exception>
    private static void Verify(IReadOnlyDictionary<string, object?>[] rows)
    {
        if (rows.Length != 1 || rows[0]["id"] is not { } id || rows[0]["reading"] is not { } reading
            || Convert.ToInt32(id, CultureInfo.InvariantCulture) != ExpectedId
            || Convert.ToInt32(reading, CultureInfo.InvariantCulture) != ExpectedReading)
        {
            throw new InvalidOperationException("Unexpected selected catalog point result.");
        }
    }
}
