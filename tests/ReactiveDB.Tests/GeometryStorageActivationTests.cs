// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks geometry storage remains independent of spatial function activation.</summary>
public sealed class GeometryStorageActivationTests
{
    /// <summary>Creates the geometry table.</summary>
    private const string CreateShapes = "CREATE TABLE shapes (id INTEGER, shape GEOMETRY)";

    /// <summary>Activates the spatial functions for this connection.</summary>
    private const string LoadSpatial = "LOAD spatial";

    /// <summary>Expected canonical point text.</summary>
    private const string PointText = "POINT (1 2)";

    /// <summary>Point projection name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Spatial function requiring explicit activation.</summary>
    private const string SpatialQuery = "SELECT ST_AsText(shape) AS value FROM shapes WHERE id = 1";

    /// <summary>DDL and WKT casts work before activation while spatial functions remain gated.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task GeometryStorageWorksWithoutLoad()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateShapes, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO shapes VALUES (1, CAST('POINT (1 2)' AS GEOMETRY)), (2, NULL)", CancellationToken.None);
        var schema = await database.Current.QuerySql("DESCRIBE shapes", CancellationToken.None).ToArrayAsync();
        await Assert.That(schema[1]["column_type"]).IsEqualTo("GEOMETRY");
        var row = await database.Current.QuerySql("SELECT CAST(shape AS VARCHAR) AS value FROM shapes WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(PointText);
        await Assert.That(async () => await database.Current.QuerySql(SpatialQuery, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        var spatial = await database.Current.QuerySql(SpatialQuery, CancellationToken.None).SingleAsync();
        await Assert.That(spatial[ValueColumn]).IsEqualTo(PointText);
    }

    /// <summary>Detached writes accept WKT and scoped writes retain activated functions.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InsertValuesUsesStatementServices()
    {
        var snapshot = new DatabaseSnapshot(0, System.Collections.Immutable.ImmutableDictionary<string, ITableState>.Empty);
        var transaction = new DatabaseTransaction(snapshot, false);
        _ = await transaction.ExecuteSqlAsync(CreateShapes, CancellationToken.None);
        var count = await transaction.ExecuteSqlAsync("INSERT INTO shapes VALUES (1, 'POINT (1 2)')", CancellationToken.None);
        await Assert.That(count).IsEqualTo(1L);
        const string update = "UPDATE shapes SET id = id WHERE ST_Intersects(shape, shape)";
        await Assert.That(async () => await transaction.ExecuteSqlAsync(update, CancellationToken.None)).Throws<FormatException>();

        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateShapes, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("WITH source AS (SELECT 1 AS id) INSERT INTO shapes VALUES (1, ST_Point(1, 2))", CancellationToken.None);
        var row = await database.Current.QuerySql(SpatialQuery, CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(PointText);
    }

    /// <summary>Checkpoint and WAL recovery preserve geometry and its catalog before spatial functions are loaded.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoveryDoesNotRequireSpatialActivation()
    {
        using var root = new TransferRoot();
        var path = root.Combine("geometry.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync(CreateShapes, CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO shapes VALUES (1, 'POINT (1 2)'::GEOMETRY)", CancellationToken.None);
            await database.CheckpointAsync(CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO shapes VALUES (2, NULL)", CancellationToken.None);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        var schema = await reopened.Current.QuerySql(
            "SELECT data_type AS value FROM information_schema.columns WHERE table_name = 'shapes' AND column_name = 'shape'",
            CancellationToken.None).SingleAsync();
        await Assert.That(schema[ValueColumn]).IsEqualTo("GEOMETRY");
        var rows = await reopened.Current.QuerySql("SELECT CAST(shape AS VARCHAR) AS value FROM shapes ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int rowCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(PointText);
        await Assert.That(rows[1][ValueColumn]).IsNull();
        await Assert.That(async () => await reopened.Current.QuerySql(SpatialQuery, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        _ = await reopened.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        var spatial = await reopened.Current.QuerySql(SpatialQuery, CancellationToken.None).SingleAsync();
        await Assert.That(spatial[ValueColumn]).IsEqualTo(PointText);
    }
}
