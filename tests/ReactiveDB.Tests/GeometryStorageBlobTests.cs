// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit WKB interchange without implicit geometry/binary conversion.</summary>
public sealed class GeometryStorageBlobTests
{
    /// <summary>SQL that loads the spatial extension.</summary>
    private const string LoadSpatial = "LOAD spatial";

    /// <summary>Geometry storage fixture schema.</summary>
    private const string CreateSql = "CREATE TABLE geometries (g GEOMETRY)";

    /// <summary>Canonical point text.</summary>
    private const string PointText = "POINT (7 4)";

    /// <summary>Geometry columns round trip through explicit WKB functions after activation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExplicitWkbRoundTripThroughGeometryStorage()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateSql, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO geometries VALUES (ST_Point(7,4))", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT ST_AsWKB(g) AS binary_value FROM geometries", CancellationToken.None).SingleAsync();
        await Assert.That(row["binary_value"] is Blob).IsTrue();
        _ = await database.ExecuteSqlAsync("CREATE TABLE recovered (g GEOMETRY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO recovered SELECT ST_GeomFromWKB(ST_AsWKB(g)) FROM geometries", CancellationToken.None);
        var recovered = await database.Current.QuerySql("SELECT ST_AsText(g) AS text_value FROM recovered", CancellationToken.None).SingleAsync();
        await Assert.That(recovered["text_value"]).IsEqualTo(PointText);
    }

    /// <summary>TRY_CAST does not substitute for explicit WKB functions or accept integer conversions.</summary>
    /// <param name="expression">Unsupported conversion expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("TRY_CAST(ST_AsWKB(g) AS GEOMETRY)")]
    [Arguments("TRY_CAST(g AS BLOB)")]
    [Arguments("TRY_CAST(g AS INTEGER)")]
    [Arguments("TRY_CAST(1 AS GEOMETRY)")]
    public async Task UnsupportedConversionsReturnNull(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateSql, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO geometries VALUES (ST_Point(7,4))", CancellationToken.None);
        var row = await database.Current.QuerySql($"SELECT {expression} AS converted FROM geometries", CancellationToken.None).SingleAsync();
        await Assert.That(row["converted"]).IsNull();
    }

    /// <summary>Insertion cannot implicitly reinterpret a valid WKB blob as a geometry.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BlobInsertionRequiresExplicitGeometryDecoder()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateSql, CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO geometries VALUES (ST_AsWKB(ST_Point(7,4)))", CancellationToken.None))
            .Throws<FormatException>();
        await Assert.That(await database.Current.QuerySql("SELECT g FROM geometries", CancellationToken.None).AnyAsync()).IsFalse();
    }
}
