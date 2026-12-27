// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies that a spatial index never treats a constant with unknown bounds as empty.</summary>
[System.Diagnostics.DebuggerDisplay("Spatial index budget tests")]
public sealed class SpatialIndexBudgetTests
{
    /// <summary>Uses the complete scan when the constant exceeds the bounds budget.</summary>
    /// <param name="repeats">Repeated positions in the polygon.</param>
    /// <param name="scan">Expected access path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, SpatialScan)]
    [Arguments(1_000_001, SequentialScan)]
    public async Task LargeConstantsKeepTheirMatches(int repeats, string scan)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE a (id INTEGER, g GEOMETRY); INSERT INTO a VALUES (1, 'POINT (5 5)'), (2, 'POINT (50 50)'); CREATE INDEX i ON a USING RTREE (g)",
            CancellationToken.None);
        var sql = $"SELECT id FROM a WHERE ST_Intersects(g, ST_GeomFromText('POLYGON ((0 0' || repeat(', 0 10', {repeats}) || ', 10 10, 10 0, 0 0))'))";
        await Assert.That(await ReadAsync(database.Current, sql)).IsEqualTo("1");
        await Assert.That(await PlanAsync(database.Current, sql)).IsEqualTo(scan);
    }
}
