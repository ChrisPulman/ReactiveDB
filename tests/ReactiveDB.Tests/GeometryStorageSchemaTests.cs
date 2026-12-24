// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared result types of loaded spatial functions.</summary>
public sealed class GeometryStorageSchemaTests
{
    /// <summary>Geometry SQL type.</summary>
    private const string GeometryType = "GEOMETRY";

    /// <summary>Text SQL type.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Binary SQL type.</summary>
    private const string BlobType = "BLOB";

    /// <summary>Boolean SQL type.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>Floating-point SQL type.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Leaves unknown spatial names without an inferred return type.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task UnknownFunctionHasNoDeclaration() =>
        await Assert.That(SqlSpatialDeclaration.For("ST_UNREGISTERED")).IsNull();

    /// <summary>Retains spatial and scalar result declarations through TYPEOF and empty CTAS.</summary>
    /// <param name="expression">Loaded spatial expression.</param>
    /// <param name="expected">Expected SQL declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ST_Point(1,2)", GeometryType)]
    [Arguments("ST_GeomFromText('POINT (1 2)')", GeometryType)]
    [Arguments("ST_GeomFromWKB(ST_AsWKB(ST_Point(1,2)))", GeometryType)]
    [Arguments("ST_GeomFromGeoJSON('{\"type\":\"Point\",\"coordinates\":[1,2]}')", GeometryType)]
    [Arguments("ST_Transform(ST_Point(1,2), 'EPSG:4326', 'EPSG:3857')", GeometryType)]
    [Arguments("ST_Centroid(ST_GeomFromText('LINESTRING (0 0,4 0)'))", GeometryType)]
    [Arguments("ST_Envelope(ST_Point(1,2))", GeometryType)]
    [Arguments("ST_Reverse(ST_GeomFromText('LINESTRING (0 0,4 0)'))", GeometryType)]
    [Arguments("ST_FlipCoordinates(ST_Point(1,2))", GeometryType)]
    [Arguments("ST_StartPoint(ST_GeomFromText('LINESTRING (0 0,4 0)'))", GeometryType)]
    [Arguments("ST_EndPoint(ST_GeomFromText('LINESTRING (0 0,4 0)'))", GeometryType)]
    [Arguments("ST_PointN(ST_GeomFromText('LINESTRING (0 0,4 0)'),1)", GeometryType)]
    [Arguments("ST_LineInterpolatePoint(ST_GeomFromText('LINESTRING (0 0,4 0)'),0.5)", GeometryType)]
    [Arguments("ST_LineSubstring(ST_GeomFromText('LINESTRING (0 0,4 0)'),0.25,0.75)", GeometryType)]
    [Arguments("ST_Point(NULL, NULL)", GeometryType)]
    [Arguments("ST_GeomFromText(NULL)", GeometryType)]
    [Arguments("ST_X(ST_Point(1,2))", DoubleType)]
    [Arguments("ST_LineLocatePoint(ST_GeomFromText('LINESTRING (0 0,4 0)'),ST_Point(2,0))", DoubleType)]
    [Arguments("ST_X(NULL)", DoubleType)]
    [Arguments("ST_AsText(ST_Point(1,2))", TextType)]
    [Arguments("ST_AsText(NULL)", TextType)]
    [Arguments("ST_AsWKB(ST_Point(1,2))", BlobType)]
    [Arguments("ST_AsWKB(NULL)", BlobType)]
    [Arguments("ST_IsEmpty(ST_Point(1,2))", BooleanType)]
    [Arguments("ST_IsEmpty(NULL)", BooleanType)]
    public async Task EmptyCtasAndTypeof(string expression, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        var inspected = await database.Current.QuerySql($"SELECT typeof({expression}) AS kind", CancellationToken.None).SingleAsync();
        await Assert.That(inspected["kind"]).IsEqualTo(expected);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE output AS SELECT {expression} AS value WHERE FALSE", CancellationToken.None);
        var schema = await database.Current.QuerySql("DESCRIBE output", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(expected);
        var rows = await database.Current.QuerySql("SELECT value FROM output", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Retains scalar execution values alongside their declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarValues()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        const string sql = "SELECT ST_X(ST_Point(2,3)) AS x, ST_AsText(ST_Point(2,3)) AS text, "
            + "ST_AsWKB(ST_Point(2,3)) AS bytes, ST_IsEmpty(ST_GeomFromText('POINT EMPTY')) AS empty";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const double x = 2;
        const int pointBytes = 21;
        await Assert.That(row["x"]).IsEqualTo(x);
        await Assert.That(row["text"]).IsEqualTo("POINT (2 3)");
        await Assert.That(((Blob)row["bytes"]!).Bytes.Length).IsEqualTo(pointBytes);
        await Assert.That((bool)row["empty"]!).IsTrue();
    }
}
