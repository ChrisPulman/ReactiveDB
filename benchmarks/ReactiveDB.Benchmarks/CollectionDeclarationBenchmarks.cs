// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares empty and populated projections carrying nested collection declarations.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nested collection declaration, rows={Rows}")]
public class CollectionDeclarationBenchmarks
{
    /// <summary>Number of populated input rows.</summary>
    private const int PopulatedRows = 4096;

    /// <summary>Shared nested-list projection containing sort, slice and grade operations.</summary>
    private const string Query = "SELECT list_sort(items) AS sorted, list_slice(items, 1, 2) AS sliced, list_grade_up(items) AS graded FROM collections";

    /// <summary>Database holding the declared nested-list column.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the input size, including an empty typed relation.</summary>
    [Params(0, PopulatedRows)]
    public int Rows { get; set; }

    /// <summary>Creates a typed relation and optionally populates nested list values.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE collections (items INTEGER[][])", CancellationToken.None);
        if (Rows != 0)
        {
            _ = await _database.ExecuteSqlAsync($"INSERT INTO collections SELECT [[3,1],[2,4],[1,2]] FROM range({Rows}) t(i)", CancellationToken.None);
        }
    }

    /// <summary>Materializes the collection transformations for the selected input size.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Project() =>
        _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
}
