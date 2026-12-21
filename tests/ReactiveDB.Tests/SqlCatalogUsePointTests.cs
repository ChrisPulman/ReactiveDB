// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks qualified primary-key projection bindings across alias and table changes.</summary>
public sealed class SqlCatalogUsePointTests
{
    /// <summary>Reused SQL string shared across catalogs and connections.</summary>
    private const string Lookup = "SELECT label FROM remote.events WHERE id = 1";

    /// <summary>Selected text column.</summary>
    private const string Label = "label";

    /// <summary>Cached syntax must resolve aliases, layouts and snapshots on every execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RebindsOnDetachAndReplacement()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        var first = new Database();
        var second = new Database();
        _ = await first.ExecuteBatchAsync("CREATE TABLE events (id INTEGER PRIMARY KEY, label VARCHAR); INSERT INTO events VALUES (1,'old')", token);
        _ = await second.ExecuteBatchAsync("CREATE TABLE events (label VARCHAR, id BIGINT PRIMARY KEY); INSERT INTO events VALUES ('other',1)", token);
        const string alias = "remote";
        await connection.AttachAsync(alias, first, false, token);
        var captured = connection.QuerySql(Lookup, token);
        _ = await first.ExecuteSqlAsync("UPDATE events SET label = 'changed'", token);
        await Assert.That((await connection.QuerySql(Lookup, token).SingleAsync(token))[Label]).IsEqualTo("changed");
        await connection.DetachAsync(alias, token);
        await connection.AttachAsync(alias, second, true, token);
        await Assert.That((await connection.QuerySql(Lookup, token).SingleAsync(token))[Label]).IsEqualTo("other");
        await Assert.That((await captured.SingleAsync(token))[Label]).IsEqualTo("old");
    }

    /// <summary>Explicit primary and attached schema names are distinct from local schemas.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiersAndFallbacks()
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var remote = new Database();
        _ = await primary.ExecuteBatchAsync("CREATE SCHEMA local; CREATE TABLE local.events (id INTEGER PRIMARY KEY, label VARCHAR); INSERT INTO local.events VALUES (1,'local')", token);
        _ = await remote.ExecuteBatchAsync("CREATE SCHEMA app; CREATE TABLE app.events (id INTEGER PRIMARY KEY, label VARCHAR); INSERT INTO app.events VALUES (1,'app')", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("remote", remote, false, token);
        var local = await connection.QuerySql("SELECT label FROM local.events WHERE id = 1", token).SingleAsync(token);
        await Assert.That(local[Label]).IsEqualTo("local");
        _ = await connection.ExecuteSqlAsync("USE remote", token);
        var selected = await connection.QuerySql("SELECT label FROM remote.app.events WHERE id = 1", token).SingleAsync(token);
        await Assert.That(selected[Label]).IsEqualTo("app");
        var explicitPrimary = await connection.QuerySql("SELECT label FROM reactivedb.local.events WHERE id = 1", token).SingleAsync(token);
        await Assert.That(explicitPrimary[Label]).IsEqualTo("local");
        var context = await connection.QuerySql("SELECT current_catalog AS c FROM remote.app.events WHERE id = 1", token).SingleAsync(token);
        await Assert.That(context["c"]).IsEqualTo("remote");
        var computed = await connection.QuerySql("SELECT id + 1 AS x FROM remote.app.events WHERE id = 1", token).SingleAsync(token);
        await Assert.That(computed.ContainsKey("x")).IsTrue();
    }
}
