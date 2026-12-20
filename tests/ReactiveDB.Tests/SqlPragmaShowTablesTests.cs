// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks no-argument PRAGMA table discovery against pinned and staged catalogs.</summary>
public class SqlPragmaShowTablesTests
{
    /// <summary>Checks command aliases share ordinary table discovery and expanded metadata.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ListsTablesAndExpandedMetadata()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE inventory (id INTEGER, label VARCHAR)", default);
        var names = await db.Current.QuerySql("pragma SHOW_TABLES();", default).ToArrayAsync();
        await Assert.That(names.Length).IsEqualTo(1);
        await Assert.That(names[0]["name"]).IsEqualTo("inventory");
        var expanded = await db.Current.QuerySql("PRAGMA show_tables_expanded", default).ToArrayAsync();
        var ordinary = await db.Current.QuerySql("SHOW ALL TABLES", default).ToArrayAsync();
        await Assert.That(expanded.Length).IsEqualTo(ordinary.Length);
        await Assert.That(expanded[0]["name"]).IsEqualTo(ordinary[0]["name"]);
        await Assert.That(expanded[0].Count).IsEqualTo(ordinary[0].Count);
        foreach (var key in ordinary[0].Keys)
        {
            await Assert.That(expanded[0].ContainsKey(key)).IsTrue();
        }
    }

    /// <summary>Checks snapshot isolation and transaction-local catalog discovery.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task UsesPinnedAndStagedCatalogs()
    {
        var db = new Database();
        var before = db.Current;
        _ = await db.WriteAsync(
            static async (transaction, cancellationToken) =>
            {
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE staged (id INTEGER)", cancellationToken);
                var rows = await transaction.QuerySql("PRAGMA show_tables", cancellationToken).ToArrayAsync(cancellationToken);
                await Assert.That(rows.Length).IsEqualTo(1);
                await Assert.That(rows[0]["name"]).IsEqualTo("staged");
            },
            default);
        await Assert.That(await before.QuerySql("PRAGMA show_tables", default).CountAsync()).IsEqualTo(0);
        await Assert.That(await db.Current.QuerySql("PRAGMA show_tables_expanded()", default).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Rejects arguments and trailing executable SQL.</summary>
    /// <param name="sql">Malformed command.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("PRAGMA show_tables(1)")]
    [Arguments("PRAGMA show_tables_expanded = 1")]
    [Arguments("PRAGMA show_tables; SELECT 1")]
    public async Task RejectsArguments(string sql)
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql(sql, default).ToArrayAsync()).Throws<FormatException>();
    }
}
