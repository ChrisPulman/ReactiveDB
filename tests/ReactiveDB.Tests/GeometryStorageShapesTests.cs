// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks persisted geometry families retain their structure through WKB interchange.</summary>
public sealed class GeometryStorageShapesTests
{
    /// <summary>The spatial activation statement.</summary>
    private const string LoadSpatial = "LOAD spatial";

    /// <summary>Every geometry family, including empty and polygon-hole shapes, survives checkpoint recovery and WKB conversion.</summary>
    /// <param name="wkt">Input geometry text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("POINT (1 2)")]
    [Arguments("LINESTRING (0 0, 3 4)")]
    [Arguments("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (3 3, 7 3, 7 7, 3 7, 3 3))")]
    [Arguments("MULTIPOINT ((1 2), (3 4))")]
    [Arguments("MULTILINESTRING ((0 0, 1 1), (2 2, 3 3))")]
    [Arguments("MULTIPOLYGON (((0 0, 4 0, 4 4, 0 0)), ((10 10, 12 10, 12 12, 10 10)))")]
    [Arguments("GEOMETRYCOLLECTION (POINT (1 2), LINESTRING (0 0, 3 4), MULTIPOINT ((5 6)))")]
    [Arguments("POINT EMPTY")]
    [Arguments("LINESTRING EMPTY")]
    [Arguments("POLYGON EMPTY")]
    [Arguments("MULTIPOINT EMPTY")]
    [Arguments("MULTILINESTRING EMPTY")]
    [Arguments("MULTIPOLYGON EMPTY")]
    [Arguments("GEOMETRYCOLLECTION EMPTY")]
    public async Task CheckpointAndBinaryRoundTrip(string wkt)
    {
        using var root = new TransferRoot();
        var path = root.Combine("geometry.rdb");
        var token = CancellationToken.None;
        const string query = "SELECT ST_AsText(g) AS text, ST_AsWKB(g) AS binary, "
            + "ST_AsText(ST_GeomFromWKB(ST_AsWKB(g))) AS copied, ST_GeometryType(g) AS kind, ST_IsEmpty(g) AS empty FROM shapes";
        IReadOnlyDictionary<string, object?> original;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteSqlAsync(LoadSpatial, token);
            _ = await db.ExecuteSqlAsync("CREATE TABLE shapes (g GEOMETRY)", token);
            _ = await db.ExecuteSqlAsync($"INSERT INTO shapes VALUES ('{wkt}')", token);
            original = await db.Current.QuerySql(query, token).SingleAsync();
            await db.CheckpointAsync(token);
        }

        await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
        _ = await recovered.ExecuteSqlAsync(LoadSpatial, token);
        var row = await recovered.Current.QuerySql(query, token).SingleAsync();
        foreach (var field in original)
        {
            await Assert.That(row[field.Key]).IsEqualTo(field.Value);
        }

        await Assert.That(row["binary"]).IsTypeOf<Blob>();
        await Assert.That(row["copied"]).IsEqualTo(row["text"]);
        var declaration = await recovered.Current.QuerySql("DESCRIBE shapes", token).SingleAsync();
        await Assert.That(declaration["column_type"]).IsEqualTo("GEOMETRY");
    }
}
