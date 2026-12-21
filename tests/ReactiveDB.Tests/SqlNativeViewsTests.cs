// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the native view catalog.</summary>
public sealed class SqlNativeViewsTests
{
    /// <summary>Lists view metadata and shares object identifiers with the relation catalog.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ViewsReflectCapturedDefinitions()
    {
        const int reportingSchemaId = 3;
        const int viewColumnCount = 2;
        var db = new Database();
        var token = CancellationToken.None;
        var empty = await db.Current.QuerySql("SELECT * FROM reactivedb_views()", token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
        _ = await db.ExecuteSqlAsync("CREATE SCHEMA reporting", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE reporting.items (id INT, label TEXT)", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW reporting.visible AS SELECT id, label FROM reporting.items", token);
        var rows = await db.Current.QuerySql("SELECT * FROM reactivedb_views() WHERE view_name = 'visible'", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["database_name"]).IsEqualTo("reactivedb");
        await Assert.That(rows[0]["database_oid"]).IsEqualTo(0);
        await Assert.That(rows[0]["schema_name"]).IsEqualTo("reporting");
        await Assert.That(rows[0]["schema_oid"]).IsEqualTo(reportingSchemaId);
        await Assert.That(rows[0]["column_count"]).IsEqualTo(viewColumnCount);
        await Assert.That((bool)rows[0]["temporary"]!).IsFalse();
        await Assert.That((bool)rows[0]["internal"]!).IsFalse();
        await Assert.That(rows[0]["comment"]).IsNull();
        await Assert.That(rows[0]["tags"]).IsNull();
        await Assert.That(rows[0]["sql"]).IsEqualTo("SELECT id, label FROM reporting.items");
        var joined = await db.Current.QuerySql(
            "SELECT v.view_name FROM reactivedb_views() v JOIN reactivedb_tables() t ON v.view_oid = t.table_oid WHERE t.table_name = 'visible'",
            token).ToArrayAsync(token);
        await Assert.That(joined.Length).IsEqualTo(1);
    }

    /// <summary>Cancellation propagates when reading catalog metadata.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ViewsHonorCancellation()
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql("SELECT * FROM reactivedb_views()", new(true)).ToArrayAsync(new(true)))
            .Throws<OperationCanceledException>();
    }
}
