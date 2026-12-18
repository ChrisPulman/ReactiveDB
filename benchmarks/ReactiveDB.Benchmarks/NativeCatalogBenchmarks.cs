// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures native metadata result materialization.</summary>
[MemoryDiagnoser]
public class NativeCatalogBenchmarks
{
    /// <summary>Materializes native table metadata.</summary>
    /// <returns>Inserted metadata row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async ValueTask<long> Tables()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT)", CancellationToken.None).ConfigureAwait(false);
        return await db.ExecuteSqlAsync("CREATE TABLE metadata AS SELECT * FROM reactivedb_tables()", CancellationToken.None).ConfigureAwait(false);
    }
}
