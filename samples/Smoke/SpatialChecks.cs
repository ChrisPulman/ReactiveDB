// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises spatial services through materialized public SQL under Native AOT.</summary>
internal static class SpatialChecks
{
    /// <summary>Catalog fields needed to verify spatial activation.</summary>
    private const string CatalogSql = "SELECT installed, loaded FROM information_schema.extensions WHERE extension_name = 'spatial'";

    /// <summary>Polygon with a square hole for measurement and predicate checks.</summary>
    private const string Polygon = "ST_GeomFromText('POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (3 3, 7 3, 7 7, 3 7, 3 3))')";

    /// <summary>Checks isolated activation, serialization, measurements, projections and filters.</summary>
    /// <returns>Whether all materialized results match their expected types and values.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var database = new Database();
        var isolated = new Database();
        var before = await database.Current.QuerySql(CatalogSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (!CatalogMatches(before, false)
            || !await RejectsSpatialAsync(database.Current).ConfigureAwait(false))
        {
            return false;
        }

        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None).ConfigureAwait(false);
        var after = await database.Current.QuerySql(CatalogSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        var other = await isolated.Current.QuerySql(CatalogSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (!CatalogMatches(after, true)
            || !CatalogMatches(other, false)
            || !await RejectsSpatialAsync(isolated.Current).ConfigureAwait(false))
        {
            return false;
        }

        return await VerifyConversionsAsync(database.Current).ConfigureAwait(false)
            && await VerifyMeasurementsAsync(database.Current).ConfigureAwait(false)
            && await VerifyLineAsync(database.Current).ConfigureAwait(false)
            && await VerifyTransformAsync(database.Current).ConfigureAwait(false)
            && await VerifySpheroidAsync(database.Current).ConfigureAwait(false);
    }

    /// <summary>Exercises bounds, centroids, transformations and indexed vertices after trimming.</summary>
    /// <param name="snapshot">Loaded database snapshot.</param>
    /// <returns>Whether the four spatial families are bound correctly.</returns>
    private static async Task<bool> VerifyLineAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string sql = """
            SELECT ST_XMax(ST_Point(4,0)) AS xmax,
                   ST_AsText(ST_Centroid(ST_GeomFromText('LINESTRING (0 0,4 0)'))) AS center_text,
                   ST_AsText(ST_FlipCoordinates(ST_Point(2,3))) AS flipped,
                   ST_AsText(ST_PointN(ST_GeomFromText('LINESTRING (0 0,4 0)'),-1)) AS last_vertex
            """;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const double maximum = 4D;
        return row["xmax"] is maximum && row["center_text"] is "POINT (2 0)"
            && row["flipped"] is "POINT (3 2)" && row["last_vertex"] is "POINT (4 0)";
    }

    /// <summary>Checks the installation and activation flags without converting their types.</summary>
    /// <param name="row">Materialized extension catalog row.</param>
    /// <param name="expected">Expected state of both flags.</param>
    /// <returns>Whether both flags are booleans matching the expected state.</returns>
    private static bool CatalogMatches(IReadOnlyDictionary<string, object?> row, bool expected)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["installed"] is bool installed && installed == expected
            && row["loaded"] is bool loaded && loaded == expected;
    }

    /// <summary>Checks that an unloaded database cannot evaluate spatial expressions.</summary>
    /// <param name="snapshot">Unloaded database snapshot.</param>
    /// <returns>Whether evaluation rejects the unavailable function.</returns>
    private static async Task<bool> RejectsSpatialAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        try
        {
            _ = await snapshot.QuerySql("SELECT ST_X(ST_Point(1,2)) AS x", CancellationToken.None).SingleAsync().ConfigureAwait(false);
            return false;
        }
        catch (FormatException)
        {
            return true;
        }
    }

    /// <summary>Checks typed coordinates from WKT, WKB and GeoJSON round trips.</summary>
    /// <param name="snapshot">Loaded database snapshot.</param>
    /// <returns>Whether conversion results match.</returns>
    private static async Task<bool> VerifyConversionsAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string sql = """
            SELECT ST_X(ST_GeomFromText('POINT (7 4)')) AS text_x,
            ST_Y(ST_GeomFromText('POINT (7 4)')) AS text_y,
            ST_X(ST_GeomFromWKB(ST_AsWKB(ST_Point(7,4)))) AS binary_x,
            ST_Y(ST_GeomFromWKB(ST_AsWKB(ST_Point(7,4)))) AS binary_y,
            ST_X(ST_GeomFromGeoJSON(ST_AsGeoJSON(ST_Point(7,4)))) AS json_x,
            ST_Y(ST_GeomFromGeoJSON(ST_AsGeoJSON(ST_Point(7,4)))) AS json_y,
            ST_AsText(ST_GeomFromGeoJSON(ST_AsGeoJSON(ST_Point(7,4)))) AS text,
            ST_AsWKB(NULL) AS missing
            """;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const double expectedX = 7D;
        const double expectedY = 4D;
        return row["text_x"] is expectedX && row["text_y"] is expectedY
            && row["binary_x"] is expectedX && row["binary_y"] is expectedY
            && row["json_x"] is expectedX && row["json_y"] is expectedY
            && row["text"] is "POINT (7 4)" && row["missing"] is null;
    }

    /// <summary>Checks planar scalars and every materialized spatial filter result.</summary>
    /// <param name="snapshot">Loaded database snapshot.</param>
    /// <returns>Whether measurements and filtering match.</returns>
    private static async Task<bool> VerifyMeasurementsAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string sql = $"SELECT ST_Area({Polygon}) AS area, ST_Perimeter({Polygon}) AS perimeter, ST_Length(ST_GeomFromText('LINESTRING (0 0, 3 4)')) AS length";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        var matches = await snapshot.QuerySql($"SELECT i FROM range(12) t(i) WHERE ST_Contains({Polygon}, ST_Point(i,i)) ORDER BY i", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        const double expectedArea = 84D;
        const double expectedPerimeter = 56D;
        const double expectedLength = 5D;
        const int expectedMatches = 4;
        const long second = 2L;
        const long third = 8L;
        const long fourth = 9L;
        return row["area"] is expectedArea && row["perimeter"] is expectedPerimeter && row["length"] is expectedLength
            && matches.Length == expectedMatches && matches[0]["i"] is 1L && matches[1]["i"] is second
            && matches[2]["i"] is third && matches[3]["i"] is fourth;
    }

    /// <summary>Checks projected metres and inverse coordinates.</summary>
    /// <param name="snapshot">Loaded database snapshot.</param>
    /// <returns>Whether forward and inverse results match within tolerance.</returns>
    private static async Task<bool> VerifyTransformAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string sql = """
            SELECT ST_X(p) AS x, ST_Y(p) AS y,
            ST_X(ST_Transform(p,'EPSG:3857','EPSG:4326',true)) AS longitude,
            ST_Y(ST_Transform(p,'EPSG:3857','EPSG:4326',true)) AS latitude
            FROM (SELECT ST_Transform(ST_Point(1,2),'EPSG:4326','EPSG:3857',true) AS p) t
            """;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const double expectedX = 111319.49079327357D;
        const double expectedY = 222684.20850554405D;
        const double tolerance = 0.000001D;
        const double expectedLatitude = 2D;
        return row["x"] is double x && Math.Abs(x - expectedX) < tolerance
            && row["y"] is double y && Math.Abs(y - expectedY) < tolerance
            && row["longitude"] is double longitude && Math.Abs(longitude - 1D) < tolerance
            && row["latitude"] is double latitude && Math.Abs(latitude - expectedLatitude) < tolerance;
    }

    /// <summary>Checks ellipsoidal distance and a proximity filter with one matching point.</summary>
    /// <param name="snapshot">Loaded database snapshot.</param>
    /// <returns>Whether spheroid results match.</returns>
    private static async Task<bool> VerifySpheroidAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string sql = """
            SELECT ST_Distance_Spheroid(ST_Point(0,0),ST_Point(1,0)) AS distance,
            ST_DWithin_Spheroid(ST_Point(0,0),ST_Point(0,0),0) AS near,
            ST_DWithin_Spheroid(ST_Point(1,0),ST_Point(0,0),0) AS far
            """;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const string filter = "SELECT i FROM range(2) t(i) WHERE ST_DWithin_Spheroid(ST_Point(i,0),ST_Point(0,0),0)";
        var match = await snapshot.QuerySql(filter, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const double expectedDistance = 111319.49079327357D;
        const double tolerance = 0.000001D;
        return row["distance"] is double distance && Math.Abs(distance - expectedDistance) < tolerance
            && row["near"] is true && row["far"] is false && match["i"] is 0L;
    }
}
