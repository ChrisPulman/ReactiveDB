// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests selection of the first ordered row for each distinct key.</summary>
public sealed class DistinctOnTests
{
    /// <summary>Two expected rows.</summary>
    private const int Two = 2;

    /// <summary>Three expected rows.</summary>
    private const int Three = 3;

    /// <summary>First input label.</summary>
    private const string First = "first";

    /// <summary>Second input label.</summary>
    private const string Second = "second";

    /// <summary>Additional input label.</summary>
    private const string Other = "other";

    /// <summary>Rejects malformed duplicate elimination clauses.</summary>
    /// <param name="list">Malformed list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("() i")]
    [Arguments("(i,) i")]
    [Arguments("(i)")]
    public async Task InvalidList(string list)
    {
        var sql = $"SELECT DISTINCT ON {list} FROM range(2) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).Throws<FormatException>();
    }

    /// <summary>Filters and skips unique rows before stopping at the limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StreamingPage()
    {
        const string sql = "SELECT DISTINCT ON(i) i FROM (VALUES (0),(1),(1),(2),(3)) t(i) WHERE i > 0 LIMIT 1 OFFSET 1";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(Two);
        var count = await new Database().Current.QuerySql("SELECT DISTINCT i FROM range(2) t(i) LIMIT 0", CancellationToken.None).CountAsync();
        await Assert.That(count).IsEqualTo(0);
    }

    /// <summary>Reuses a generated alias when sorting and grouping.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SequenceKeys()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE s", CancellationToken.None);
        const string sql = "SELECT DISTINCT nextval('s') AS id FROM range(2) t(i) ORDER BY id DESC";
        var rows = await database.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows[0]["id"]).IsEqualTo((long)Two);
        await Assert.That(rows[1]["id"]).IsEqualTo(1L);
        const string hidden = "SELECT DISTINCT ON (i) nextval('s') AS id FROM range(2) t(i) ORDER BY i DESC";
        var more = await database.ExecuteReturningAsync(hidden, CancellationToken.None);
        await Assert.That(more[1]["id"]).IsEqualTo((long)Three);
    }

    /// <summary>Chooses the highest ranked row for each key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedTopPerKey()
    {
        const string sql = "SELECT DISTINCT ON (k) k, name FROM (VALUES ('a','low',1), ('b','bee',2), ('a','high',3)) t(k,name,score) ORDER BY k, score DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["name"]).IsEqualTo("high");
        await Assert.That(rows[1]["name"]).IsEqualTo("bee");
    }

    /// <summary>Uses a key that is absent from the projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnprojectedKey()
    {
        const string sql = "SELECT DISTINCT ON (k) name FROM (VALUES ('a','first',1), ('a','second',2), ('b','other',3)) t(k,name,score) ORDER BY k, score DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["name"]).IsEqualTo(Second);
        await Assert.That(rows[1]["name"]).IsEqualTo(Other);
    }

    /// <summary>Groups equal null components together while distinguishing composite keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleKeysAndNulls()
    {
        const string sql = "SELECT DISTINCT ON (a, b) name FROM (VALUES (NULL,'x','first'), (NULL,'x','duplicate'), "
            + "(NULL,'y','second'), ('a',NULL,'third'), ('a',NULL,'duplicate')) t(a,b,name) ORDER BY a NULLS FIRST, b NULLS FIRST";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[0]["name"]).IsEqualTo(First);
        await Assert.That(rows[1]["name"]).IsEqualTo(Second);
        await Assert.That(rows[Two]["name"]).IsEqualTo("third");
    }

    /// <summary>Evaluates an expression as the distinct key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExpressionKey()
    {
        const string sql = "SELECT DISTINCT ON (UPPER(k)) name FROM (VALUES ('a','first',1), ('A','winner',2), ('b','other',3)) t(k,name,score) ORDER BY UPPER(k), score DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["name"]).IsEqualTo("winner");
        await Assert.That(rows[1]["name"]).IsEqualTo(Other);
    }

    /// <summary>Preserves input order when ordering expressions tie.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StableTies()
    {
        const string sql = "SELECT DISTINCT ON (k) name FROM (VALUES ('a','first',1), ('a','second',1), ('b','third',1)) t(k,name,score) ORDER BY k, score";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["name"]).IsEqualTo(First);
        await Assert.That(rows[1]["name"]).IsEqualTo("third");
    }

    /// <summary>Applies offset and limit to the deduplicated rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LimitAndOffsetFollowElimination()
    {
        const string sql = "SELECT DISTINCT ON (k) name FROM (VALUES ('a','a1',1), ('a','a2',2), ('b','b1',1), ('b','b2',2), ('c','c1',1)) t(k,name,score) ORDER BY k, score DESC LIMIT 1 OFFSET 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("b2");
    }

    /// <summary>Eliminates duplicates after joining rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task JoinedRows()
    {
        const string sql = "SELECT DISTINCT ON (l.k) l.k, r.name FROM (VALUES (1), (2)) l(k) "
            + "JOIN (VALUES (1,'low',1), (1,'high',2), (2,'other',3)) r(k,name,score) ON l.k = r.k ORDER BY l.k, r.score DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["name"]).IsEqualTo("high");
        await Assert.That(rows[1]["name"]).IsEqualTo(Other);
    }

    /// <summary>Uses first encountered rows without ordering and resets state on replay.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnorderedQueryReplays()
    {
        const string sql = "SELECT DISTINCT ON (k) name FROM (VALUES ('b','first'), ('a','second'), ('b','duplicate')) t(k,name)";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        var first = await query.ToArrayAsync();
        var replay = await query.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(Two);
        await Assert.That(replay.Length).IsEqualTo(Two);
        await Assert.That(first[0]["name"]).IsEqualTo(First);
        await Assert.That(first[1]["name"]).IsEqualTo(Second);
        await Assert.That(replay[0]["name"]).IsEqualTo(First);
        await Assert.That(replay[1]["name"]).IsEqualTo(Second);
    }
}
