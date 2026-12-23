// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structural geometry grouping, ordering and join equality in stored columns.</summary>
public sealed class GeometryStorageGroupingTests
{
    /// <summary>Count projection column.</summary>
    private const string CountColumn = "n";

    /// <summary>Repeated point representation.</summary>
    private const string FirstPoint = "POINT (1 2)";

    /// <summary>Number of distinct values including null.</summary>
    private const int GroupCount = 5;

    /// <summary>Duplicate point multiplicity.</summary>
    private const long DuplicateCount = 2;

    /// <summary>Self-join cardinality excludes null and squares duplicate multiplicity.</summary>
    private const long JoinCount = 7;

    /// <summary>Groups duplicate structures and sorts by kind, dimension and coordinate sequence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupingAndDistinctUseStructuralGeometry()
    {
        var database = await CreateAsync();
        var rows = await database.Current.QuerySql("SELECT g,ST_AsText(g) AS wkt,COUNT(*) AS n FROM shapes GROUP BY g ORDER BY g NULLS LAST", CancellationToken.None).ToArrayAsync();
        string?[] expected = [FirstPoint, "POINT (2 1)", "POINT Z (0 0 0)", "LINESTRING (-5 -5, 0 0)", null];
        await Assert.That(rows.Length).IsEqualTo(GroupCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["wkt"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index][CountColumn]).IsEqualTo(index == 0 ? DuplicateCount : 1L);
        }

        var distinct = await database.Current.QuerySql("SELECT g FROM (SELECT DISTINCT g FROM shapes) q ORDER BY g NULLS LAST", CancellationToken.None).ToArrayAsync();
        await Assert.That(distinct.Length).IsEqualTo(GroupCount);
        var count = await database.Current.QuerySql("SELECT COUNT(DISTINCT g) AS n FROM shapes", CancellationToken.None).SingleAsync();
        await Assert.That(count[CountColumn]).IsEqualTo((long)GroupCount - 1);
    }

    /// <summary>Geometry equality joins match duplicate structures and exclude null keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeometryJoinPreservesDuplicateMultiplicity()
    {
        var database = await CreateAsync();
        var row = await database.Current.QuerySql("SELECT COUNT(*) AS n FROM shapes a JOIN shapes b ON a.g=b.g", CancellationToken.None).SingleAsync();
        await Assert.That(row[CountColumn]).IsEqualTo(JoinCount);
    }

    /// <summary>Creates stored geometries from WKT with duplicate and null values.</summary>
    /// <returns>Initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE shapes(g GEOMETRY)", CancellationToken.None);
        const string insert = "INSERT INTO shapes SELECT ST_GeomFromText(w) FROM (VALUES "
            + "('POINT (1 2)'),('POINT (1 2)'),('POINT (2 1)'),('POINT Z (0 0 0)'),('LINESTRING (-5 -5, 0 0)'),(NULL)) t(w)";
        _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
        return database;
    }
}
