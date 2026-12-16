// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested struct expansion through paths and declared schemas.</summary>
public sealed class NestedStarTests
{
    /// <summary>Checks nested wildcard modifiers and qualified derived paths.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Paths()
    {
        const int two = 2;
        const int three = 3;
        const string source = " FROM (SELECT struct_pack(child := struct_pack(a := 1,b := 2,c := 3)) AS s) t";
        await GroupingAssertions.CheckAsync($"SELECT s.child.*{source}", [[1, two, three]]);
        await GroupingAssertions.CheckAsync($"SELECT t.s.child.* EXCLUDE (b) RENAME (a AS first){source}", [[1, three]]);
        await GroupingAssertions.CheckAsync($"SELECT s.child.* REPLACE (s.child.a + 1 AS a) EXCLUDE c{source}", [[two, two]]);
        await GroupingAssertions.CheckAsync($"SELECT q.s.child.* FROM (SELECT s{source}) q", [[1, two, three]]);
    }

    /// <summary>Checks nested unnest and recursive depth controls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Unnest()
    {
        await GroupingAssertions.CheckAsync("SELECT unnest(struct_pack(a := '.*'))", [[".*"]]);
        const int two = 2;
        const string source = " FROM (SELECT struct_pack(child := struct_pack(a := 1,deep := struct_pack(b := 2))) AS s) t";
        await GroupingAssertions.CheckAsync($"SELECT unnest(s.child, recursive := true){source}", [[1, two]]);
        await GroupingAssertions.CheckAsync($"SELECT unnest(s.child, max_depth := 2){source}", [[1, two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(s.child) FROM (SELECT struct_pack(child := struct_pack(a := 1,b := NULL)) AS s) t",
            [[1, null]]);
    }

    /// <summary>Preserves declared fields for null parent and child values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeclaredNulls()
    {
        var db = new Database();
        const string create = "CREATE TABLE nested (id INTEGER, s STRUCT(child STRUCT(a INTEGER,b INTEGER)))";
        _ = await db.ExecuteSqlAsync(create, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO nested VALUES (1,NULL),(2,struct_pack(child := NULL)),(3,struct_pack(child := struct_pack(a := 1,b := NULL)))",
            CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id, s.child.* FROM nested ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int count = 3;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["a"]).IsNull();
        await Assert.That(rows[0]["b"]).IsNull();
        await Assert.That(rows[1]["a"]).IsNull();
        await Assert.That(rows[1]["b"]).IsNull();
        const int last = 2;
        await Assert.That(rows[last]["a"]).IsEqualTo(1);
        await Assert.That(rows[last]["b"]).IsNull();
        var derived = await db.Current.QuerySql("SELECT q.s.child.* FROM (SELECT s FROM nested WHERE id=1) q", CancellationToken.None).SingleAsync();
        await Assert.That(derived["a"]).IsNull();
        await Assert.That(derived["b"]).IsNull();
    }

    /// <summary>Rejects unknown intermediate and leaf paths before expansion.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Unknown()
    {
        const string source = " FROM (SELECT struct_pack(child := struct_pack(a := 1)) AS s) t";
        foreach (var selected in new[] { "s.missing.*", "s.child.missing.*", "s.child.a.*", "s.child.* EXCLUDE missing" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {selected}{source}", CancellationToken.None).SingleAsync()).Throws<ArgumentException>();
        }
    }
}
