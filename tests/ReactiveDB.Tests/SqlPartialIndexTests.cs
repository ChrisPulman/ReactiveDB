// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies partial indexes and the proof required to use them for a scan.</summary>
public sealed class SqlPartialIndexTests
{
    /// <summary>Checks lookup eligibility and independently verifies all returned identities.</summary>
    /// <param name="filter">Conjunction to plan.</param>
    /// <param name="path">Expected index path when eligible.</param>
    /// <param name="ids">Matching rows in identifier order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("device = 'a' AND archived IS NULL", "unique index", "1")]
    [Arguments("device IN ('a','b') AND archived IS NULL", "unique index IN", "1,3")]
    [Arguments("tick = 42 AND archived IS NOT NULL", "lookup index", "2,4")]
    [Arguments("tick IN (41,42) AND archived = 9", "lookup index IN", "2")]
    [Arguments("device = 'a'", null, "1,2,4")]
    [Arguments("device IN ('a','b')", null, "1,2,3,4")]
    [Arguments("tick = 42", null, "1,2,4")]
    [Arguments("tick IN (41,42) AND archived IS NULL", null, "1,3")]
    [Arguments("device = 'a' AND archived IS NOT NULL", null, "2,4")]
    public async Task ProvesMembershipAsync(string filter, string? path, string ids)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id FROM readings WHERE {filter} ORDER BY id";
        await Assert.That(await ReadAsync(db.Current, sql)).IsEqualTo(ids);
        if (path is not null)
        {
            await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {sql}", "scan")).IsEqualTo(path);
        }
    }

    /// <summary>Checks key changes, filtered uniqueness, automatic ignore and snapshot isolation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransfersOwnershipAsync()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string active = "SELECT id FROM readings WHERE device = 'a' AND archived IS NULL";
        const string targeted = "INSERT INTO readings VALUES (8,'a',42,NULL) ON CONFLICT(device) DO NOTHING";
        await Assert.That(async () => await db.ExecuteSqlAsync(targeted, token)).Throws<FormatException>();
        var prior = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE readings SET archived = NULL WHERE id = 2", token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(prior);
        _ = await db.ExecuteSqlAsync("UPDATE readings SET archived = 1 WHERE id = 1", token);
        _ = await db.ExecuteSqlAsync("UPDATE readings SET archived = NULL WHERE id = 2", token);
        await Assert.That(await ReadAsync(prior, active)).IsEqualTo("1");
        await Assert.That(await ReadAsync(db.Current, active)).IsEqualTo("2");
        await Assert.That(await ReadAsync(db.Current, "SELECT id FROM readings WHERE tick = 42 AND archived IS NOT NULL ORDER BY id")).IsEqualTo("1,4");
        _ = await db.ExecuteSqlAsync("INSERT OR IGNORE INTO readings VALUES (5,'a',42,NULL),(6,'a',42,8)", token);
        await Assert.That(await ReadAsync(db.Current, "SELECT id FROM readings WHERE id > 4")).IsEqualTo("6");
        _ = await db.ExecuteSqlAsync("DELETE FROM readings WHERE id = 2", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (7,'a',42,NULL)", token);
        await Assert.That(await ReadAsync(db.Current, active)).IsEqualTo("7");
    }

    /// <summary>Renaming the guard keeps the index bound to the same storage field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RebindAsync()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("ALTER TABLE readings RENAME COLUMN archived TO retired", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE readings ADD COLUMN payload VARCHAR", token);
        const string query = "SELECT sql FROM reactivedb_indexes() WHERE index_name = 'current_device'";
        await Assert.That(await ReadAsync(db.Current, query)).Contains("WHERE retired IS NULL");
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO readings (id,device) VALUES (5,'a')", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE INDEX bad ON readings (id) WHERE missing IS NULL", token)).Throws<FormatException>();
    }

    /// <summary>Rejects malformed durable guard metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidGuardAsync()
    {
        using var entry = JsonDocument.Parse("""["fixture","id INTEGER PRIMARY KEY, body VARCHAR",0,[],[["ix",true,["body","id"]]]]""");
        await Assert.That(() => SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Creates live and archived records with overlapping keys.</summary>
    /// <returns>Test database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings(id INTEGER PRIMARY KEY, device TEXT, tick INTEGER, archived INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO readings VALUES (1,'a',42,NULL),(2,'a',42,9),(3,'b',41,NULL),(4,'a',42,7)", token);
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX current_device ON readings(device) WHERE archived IS NULL", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX past_tick ON readings(tick) WHERE archived IS NOT NULL", token);
        return db;
    }
}
