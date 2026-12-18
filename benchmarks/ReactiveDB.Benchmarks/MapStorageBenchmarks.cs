// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized typed map storage.</summary>
[MemoryDiagnoser]
public class MapStorageBenchmarks
{
    /// <summary>Converts and materializes a nested map column.</summary>
    /// <returns>Materialized SQL rows.</returns>
    [Benchmark]
    public async Task<object> Materialize()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE maps (v MAP(INT, MAP(BOOLEAN,VARCHAR)))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO maps VALUES (MAP([2,1],[MAP([true,false],['yes',NULL]),MAP([],[])]))", CancellationToken.None);
        return await db.Current.QuerySql("SELECT v FROM maps", CancellationToken.None).ToArrayAsync();
    }
}
