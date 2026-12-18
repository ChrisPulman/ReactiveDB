// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks statement-local sanitized extension metadata.</summary>
public sealed class ExtensionCatalogVisibilityTests
{
    /// <summary>Engine contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Catalog query shared by snapshot and transaction checks.</summary>
    private const string Query = "SELECT * FROM information_schema.extensions";

    /// <summary>Sequence projections share the catalog and spatial services of the executing statement.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SequenceReadsActivatedCatalog()
    {
        var database = new Database();
        const string sql = "SELECT nextval('s') AS id, ST_X(ST_Point(1,2)) AS x, extension_name FROM information_schema.extensions WHERE loaded = TRUE";
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE s START 1", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSTALL AND LOAD spatial", CancellationToken.None);
        var rows = await database.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["extension_name"]).IsEqualTo("spatial");
        await Assert.That(rows[0]["x"]).IsEqualTo(1D);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
    }

    /// <summary>Deferred and repeated enumeration keeps its original activation capture.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CapturesBeforeEnumeration()
    {
        var descriptor = new StaticExtensionDescriptor<object, SqlStatementBindings>(
            "spatial",
            Version,
            (Version, "2.0.0"),
            [],
            [],
            (["private-setting"], [], ["scalar"]),
            static _ => new());
        await using var dispatcher = new StaticExtensionCommandDispatcher<object, SqlStatementBindings>(
            new([descriptor]),
            Version,
            static (_, _) => ValueTask.FromResult(new SqlStatementBindings()),
            static _ => ValueTask.CompletedTask);
        var snapshot = new DatabaseSnapshot(0, ImmutableDictionary<string, ITableState>.Empty) { Extensions = new(dispatcher) };
        var transaction = new DatabaseTransaction(snapshot, false);
        var servicesBefore = snapshot.Extensions.CaptureStatement();
        await Assert.That(snapshot.Extensions.CaptureStatement()).IsSameReferenceAs(servicesBefore);
        var before = snapshot.QuerySql(Query, CancellationToken.None);
        var stagedBefore = transaction.BindSql(Query, CancellationToken.None).Rows;
        await dispatcher.TryExecuteAsync("INSTALL AND LOAD spatial", CancellationToken.None);
        await Assert.That(servicesBefore.Bindings).IsNull();
        await Assert.That(snapshot.Extensions.CaptureStatement().Bindings).IsNotNull();
        await Assert.That(snapshot.Extensions.Capture()).IsNotNull();
        foreach (var stream in new[] { before, before, stagedBefore, stagedBefore })
        {
            var rows = await stream.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That((bool)rows[0]["installed"]!).IsFalse();
            await Assert.That((bool)rows[0]["loaded"]!).IsFalse();
        }

        foreach (var stream in new[] { snapshot.QuerySql(Query, CancellationToken.None), transaction.BindSql(Query, CancellationToken.None).Rows })
        {
            var rows = await stream.ToArrayAsync();
            await Assert.That((bool)rows[0]["installed"]!).IsTrue();
            await Assert.That((bool)rows[0]["loaded"]!).IsTrue();
            await Assert.That(rows[0].ContainsKey("private-setting")).IsFalse();
        }

        _ = await transaction.ExecuteSqlAsync("CREATE VIEW extension_view AS SELECT extension_name FROM information_schema.extensions", CancellationToken.None);
        await Assert.That((await transaction.QuerySql("SELECT * FROM extension_view", CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(1);
        _ = await transaction.ExecuteSqlAsync("CREATE TABLE extension_copy AS SELECT extension_name FROM information_schema.extensions", CancellationToken.None);
        await Assert.That((await transaction.QuerySql("SELECT * FROM extension_copy", CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(1);
        await Assert.That(static () => new ExtensionStatementCapture(null, null!)).Throws<ArgumentNullException>();
        var empty = new DatabaseSnapshot(0, ImmutableDictionary<string, ITableState>.Empty);
        await Assert.That((await empty.QuerySql(Query, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(0);
        await Assert.That((await new DatabaseTransaction(empty, false).BindSql(Query, CancellationToken.None).Rows.ToArrayAsync()).Length).IsEqualTo(0);
    }
}
