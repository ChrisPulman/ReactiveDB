// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks materialized spatial SQL.</summary>
public sealed class SqlSpatialIntegrationTests
{
    /// <summary>Expected polygon area.</summary>
    private const double ExpectedArea = 84D;

    /// <summary>Expected polygon perimeter.</summary>
    private const double ExpectedPerimeter = 56D;

    /// <summary>Expected line length.</summary>
    private const double ExpectedLength = 5D;

    /// <summary>Last lower interior coordinate.</summary>
    private const int LowerInteriorEnd = 2;

    /// <summary>Number of sampled coordinates.</summary>
    private const int CoordinateCount = 12;

    /// <summary>First upper interior coordinate.</summary>
    private const int UpperInteriorStart = 8;

    /// <summary>Last upper interior coordinate.</summary>
    private const int UpperInteriorEnd = 9;

    /// <summary>Start of the hole.</summary>
    private const int HoleStart = 3;

    /// <summary>End of the hole.</summary>
    private const int HoleEnd = 7;

    /// <summary>End of the outer ring.</summary>
    private const int OuterEnd = 10;

    /// <summary>Number of contained coordinates.</summary>
    private const int ContainedCount = 4;

    /// <summary>Polygon with a square hole.</summary>
    private const string Polygon = "ST_GeomFromText('POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (3 3, 7 3, 7 7, 3 7, 3 3))')";

    /// <summary>Checks Scalars through SQL.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Scalars()
    {
        var row = await Query($"SELECT ST_Area({Polygon}) AS a, ST_Perimeter({Polygon}) AS p, ST_Length(ST_GeomFromText('LINESTRING (0 0, 3 4)')) AS l").SingleAsync();
        await Assert.That((double)row["a"]!).IsEqualTo(ExpectedArea);
        await Assert.That((double)row["p"]!).IsEqualTo(ExpectedPerimeter);
        await Assert.That((double)row["l"]!).IsEqualTo(ExpectedLength);
    }

    /// <summary>Checks CoordinatePredicates through SQL.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CoordinatePredicates()
    {
        var rows = await Query($"""
            SELECT i, ST_Contains({Polygon},ST_Point(i,i)) AS c,
            ST_Intersects(ST_Point(i,i),{Polygon}) AS x, ST_Within(ST_Point(i,i),{Polygon}) AS w FROM range(12) t(i) ORDER BY i
            """).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(CoordinateCount);
        for (int i = 0; i < CoordinateCount; i++)
        {
            await Assert.That((bool)rows[i]["c"]!).IsEqualTo(i is 1 or LowerInteriorEnd or UpperInteriorStart or UpperInteriorEnd);
            await Assert.That((bool)rows[i]["w"]!).IsEqualTo(i is 1 or LowerInteriorEnd or UpperInteriorStart or UpperInteriorEnd);
            await Assert.That((bool)rows[i]["x"]!).IsEqualTo(i <= HoleStart || i is >= HoleEnd and <= OuterEnd);
        }
    }

    /// <summary>Checks Filters through SQL.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Filters()
    {
        var rows = await Query($"SELECT i FROM range(12) t(i) WHERE ST_Contains({Polygon},ST_Point(i,i)) ORDER BY i").ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ContainedCount);
        await Assert.That(Convert.ToInt32(rows[2]["i"])).IsEqualTo(UpperInteriorStart);
    }

    /// <summary>Checks WkbRoundTrip through SQL.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WkbRoundTrip()
    {
        var row = await Query($"""
            SELECT ST_Area(ST_GeomFromWKB(ST_AsWKB({Polygon}))) AS a,
            ST_AsText(ST_GeomFromWKB(ST_AsBinary(ST_Point(7,4)))) AS t, ST_AsWKB(NULL) AS n
            """).SingleAsync();
        await Assert.That((double)row["a"]!).IsEqualTo(ExpectedArea);
        await Assert.That((string)row["t"]!).IsEqualTo("POINT (7 4)");
        await Assert.That(row["n"]).IsNull();
    }

    /// <summary>Checks JsonRoundTrip through SQL.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task JsonRoundTrip()
    {
        var row = await Query($"""
            SELECT ST_Area(ST_GeomFromGeoJSON(ST_AsGeoJSON({Polygon}))) AS a,
            ST_AsText(ST_GeomFromGeoJSON(ST_AsGeoJSON(ST_Point(7,4)))) AS t, ST_Area(NULL) AS n
            """).SingleAsync();
        await Assert.That((double)row["a"]!).IsEqualTo(ExpectedArea);
        await Assert.That((string)row["t"]!).IsEqualTo("POINT (7 4)");
        await Assert.That(row["n"]).IsNull();
    }

    /// <summary>Checks the documented point example.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DocumentedPointIntersection()
    {
        var row = await Query("SELECT ST_AsText(ST_Point(1, 2)) AS text, "
            + "ST_Intersects(ST_GeomFromText('POINT (1 2)'), ST_GeomFromText('POINT (1 2)')) AS intersects").SingleAsync();
        await Assert.That((string)row["text"]!).IsEqualTo("POINT (1 2)");
        await Assert.That((bool)row["intersects"]!).IsTrue();
    }

    /// <summary>Checks forward and inverse projection through public SQL.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TransformRoundTrip()
    {
        var row = await Query("""
            SELECT ST_X(ST_Transform(ST_Transform(ST_Point(1,2),'EPSG:4326','EPSG:3857',true),'EPSG:3857','EPSG:4326',true)) AS x,
            ST_Transform(NULL,'EPSG:4326','EPSG:3857') AS n
            """).SingleAsync();
        const double tolerance = 0.00000001;
        await Assert.That(Math.Abs((double)row["x"]! - 1D) < tolerance).IsTrue();
        await Assert.That(row["n"]).IsNull();
        var rows = await Query("SELECT i FROM range(2) t(i) WHERE ST_X(ST_Transform(ST_Point(i,0),'EPSG:4326','EPSG:3857')) > 0").ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
    }

    /// <summary>Checks ellipsoidal distances and proximity through projections and filters.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SpheroidDistanceAndFilter()
    {
        var row = await Query("""
            SELECT ST_Distance_Spheroid(ST_Point(0,0),ST_Point(0,0)) AS d,
            ST_DWithin_Spheroid(ST_Point(0,0),ST_Point(0,0),0) AS w,
            ST_Distance_Spheroid(NULL,ST_Point(0,0)) AS n,
            ST_DWithin_Spheroid(ST_Point(0,0),NULL,0) AS p
            """).SingleAsync();
        var distinct = await Query("SELECT ST_Distance_Spheroid(ST_Point(0,0),ST_Point(1,0)) AS d").SingleAsync();
        var meridian = await Query("SELECT ST_Distance_Spheroid(ST_Point(0,0),ST_Point(0,1)) AS d").SingleAsync();
        const double meridianDegreeMetres = 110574.38855779878;
        const double equatorialDegreeMetres = 111319.49079327357;
        const double distanceTolerance = 0.000001;
        await Assert.That(Math.Abs((double)distinct["d"]! - equatorialDegreeMetres) < distanceTolerance).IsTrue();
        await Assert.That(Math.Abs((double)meridian["d"]! - meridianDegreeMetres) < distanceTolerance).IsTrue();
        await Assert.That(row["d"]).IsEqualTo(0D);
        await Assert.That((bool)row["w"]!).IsTrue();
        await Assert.That(row["n"]).IsNull();
        await Assert.That(row["p"]).IsNull();
        var rows = await Query("SELECT i FROM range(2) t(i) WHERE ST_DWithin_Spheroid(ST_Point(i,0),ST_Point(0,0),0)").ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
    }

    /// <summary>Checks every function family requires activation.</summary>
    /// <param name="expression">Unbound expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ST_Point(0,0)")]
    [Arguments("ST_AsWKB(NULL)")]
    [Arguments("ST_AsGeoJSON(NULL)")]
    [Arguments("ST_Area(NULL)")]
    [Arguments("ST_Contains(NULL,NULL)")]
    [Arguments("ST_Transform(NULL,'EPSG:4326','EPSG:3857')")]
    [Arguments("ST_Distance_Spheroid(NULL,NULL)")]
    public async Task DisabledFamilies(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("INSTALL spatial", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Loaded spatial services preserve unknown-function errors.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnknownLoadedFunction() =>
        await Assert.That(static async () => await Query("SELECT missing_spatial_function()").ToArrayAsync()).Throws<FormatException>();

    /// <summary>Executes a spatial query.</summary>
    /// <param name="sql">SQL text.</param>
    /// <returns>The result stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(string sql)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        await foreach (var row in database.Current.QuerySql(sql, CancellationToken.None))
        {
            yield return row;
        }
    }
}
