// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks GEOMETRY declarations, casts and stored values.</summary>
public sealed class GeometryStorageDdlTests
{
    /// <summary>DESCRIBE type field.</summary>
    private const string ColumnType = "column_type";

    /// <summary>DESCRIBE nullability field.</summary>
    private const string Nullable = "null";

    /// <summary>Canonical type name.</summary>
    private const string Geometry = "GEOMETRY";

    /// <summary>Canonical point text.</summary>
    private const string Point = "POINT (1 2)";

    /// <summary>GEOMETRY is bundled and stores WKT before spatial functions are loaded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeometryColumnsStoreWkt()
    {
        const int columnCount = 3;
        const int requiredIndex = 2;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE places (id INTEGER, shape GEOMETRY, required GEOMETRY NOT NULL)", token);
        var schema = await db.Current.QuerySql("DESCRIBE places", token).ToArrayAsync(token);
        await Assert.That(schema.Length).IsEqualTo(columnCount);
        await Assert.That(schema[1][ColumnType]).IsEqualTo(Geometry);
        await Assert.That(schema[1][Nullable]).IsEqualTo("YES");
        await Assert.That(schema[requiredIndex][ColumnType]).IsEqualTo(Geometry);
        await Assert.That(schema[requiredIndex][Nullable]).IsEqualTo("NO");

        _ = await db.ExecuteSqlAsync("INSERT INTO places VALUES (1, 'point(1 2)', 'linestring(0 0,3 4)'), (2, NULL, 'POINT EMPTY')", token);
        var rows = await db.Current.QuerySql("SELECT CAST(shape AS VARCHAR) AS shape_text, CAST(required AS VARCHAR) AS required_text FROM places ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(rows[0]["shape_text"]).IsEqualTo(Point);
        await Assert.That(rows[0]["required_text"]).IsEqualTo("LINESTRING (0 0, 3 4)");
        await Assert.That(rows[1]["shape_text"]).IsNull();
        await Assert.That(rows[1]["required_text"]).IsEqualTo("POINT EMPTY");

        _ = await db.ExecuteSqlAsync("LOAD spatial", token);
        var spatial = await db.Current.QuerySql("SELECT ST_AsText(shape) AS result FROM places WHERE id = 1", token).SingleAsync(token);
        await Assert.That(spatial["result"]).IsEqualTo(Point);
    }

    /// <summary>Explicit and tolerant casts enforce WKT syntax and propagate null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CastsAndInvalidWkt()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string query = "SELECT CAST(CAST('point(1 2)' AS GEOMETRY) AS VARCHAR) AS text, "
            + "TRY_CAST('invalid wkt' AS GEOMETRY) AS bad, CAST(NULL AS GEOMETRY) AS missing, TYPEOF(CAST(NULL AS GEOMETRY)) AS kind";
        var row = await db.Current.QuerySql(query, token).SingleAsync(token);
        await Assert.That(row["text"]).IsEqualTo(Point);
        await Assert.That(row["bad"]).IsNull();
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["kind"]).IsEqualTo(Geometry);
        await Assert.That(async () => await db.Current.QuerySql("SELECT CAST('invalid wkt' AS GEOMETRY)", token).SingleAsync(token)).Throws<FormatException>();
    }

    /// <summary>Required geometry rejects null and malformed writes without changing the table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiredAndInvalidWrites()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE shapes (shape GEOMETRY NOT NULL)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO shapes VALUES ('POINT (1 2)')", token);
        var snapshot = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO shapes VALUES (NULL)", token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(snapshot);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO shapes VALUES ('invalid wkt')", token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(snapshot);
    }
}
