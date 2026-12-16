// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests projections across catalog, aggregation and write paths.</summary>
public sealed class ColumnSelectionTests
{
    /// <summary>Second value.</summary>
    private const int Two = 2;

    /// <summary>Third value.</summary>
    private const int Three = 3;

    /// <summary>Checks aliases against the input schema and preserves calculated value precedence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CalculatedValues()
    {
        const string sql = "SELECT 2 * COLUMNS(* REPLACE (a + b AS a)) AS 'twice_\\0', 'COLUMNS(*)' AS literal FROM (VALUES (1,2)) t(a,b)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int six = 6;
        const int four = 4;
        await Assert.That(row["twice_a"]).IsEqualTo(six);
        await Assert.That(row["twice_b"]).IsEqualTo(four);
        await Assert.That(row["literal"]).IsEqualTo("COLUMNS(*)");
    }

    /// <summary>Uses a lambda with an index and several aggregates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AggregateNames()
    {
        const string sql = "SELECT MIN(COLUMNS(lambda c, i: i > 1)), MAX(COLUMNS(* EXCLUDE id)) FROM (VALUES (1,2,3),(2,1,2)) t(id,a,b)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(1);
        await Assert.That(row["b"]).IsEqualTo(Two);
        await Assert.That(row["a_1"]).IsEqualTo(Two);
        await Assert.That(row["b_1"]).IsEqualTo(Three);
    }

    /// <summary>Uses multiple category keys with DISTINCT ON.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctKeys()
    {
        const string sql = "SELECT DISTINCT ON (COLUMNS(* EXCLUDE n)) n FROM (VALUES (1,1,1),(1,1,2),(1,2,3)) t(x,y,n) ORDER BY n DESC";
        await GroupingAssertions.CheckAsync(sql, [[Three], [Two]]);
        const string mixed = "SELECT DISTINCT ON (x, COLUMNS('^y$')) n FROM (VALUES (1,1,1),(1,1,2),(1,2,3)) t(x,y,n) ORDER BY n DESC";
        await GroupingAssertions.CheckAsync(mixed, [[Three], [Two]]);
    }

    /// <summary>Splices function arguments and skips commas inside strings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArgumentExpansion()
    {
        const string sql = "SELECT coalesce(*COLUMNS(*)) AS a1, coalesce(NULL, *COLUMNS(['b','a'])) AS b1, "
            + "coalesce(UNPACK(COLUMNS(*) + 1)) AS c1 FROM (VALUES (1,2)) t(a,b)";
        await GroupingAssertions.CheckAsync(sql, [[1, Two, Two]]);
    }

    /// <summary>Preserves scalar text literals when scanning column predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextAndPredicate()
    {
        const string sql = "SELECT * NOT LIKE 'z%' FROM (VALUES ('COLUMNS(*)',1)) t(a,z) WHERE a = 'COLUMNS(*)'";
        await GroupingAssertions.CheckAsync(sql, [["COLUMNS(*)"]]);
        const string selected = "SELECT * FROM (VALUES (NULL,1)) t(a,b) WHERE coalesce(*COLUMNS(*)) = 1";
        await GroupingAssertions.CheckAsync(selected, [[null, 1]]);
    }

    /// <summary>Reuses the same selector for unpivoting and writing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredSelection()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER, a INTEGER, b INTEGER)", CancellationToken.None);
        const string insert = "INSERT INTO items VALUES (1,2,3) RETURNING * EXCLUDE b RENAME a AS amount";
        var returned = await db.ExecuteReturningAsync(insert, CancellationToken.None);
        await Assert.That(returned[0]["amount"]).IsEqualTo(Two);
        _ = await db.ExecuteSqlAsync("CREATE TABLE copy AS SELECT * EXCLUDE b RENAME (a AS amount) FROM items WHERE id < 0", CancellationToken.None);
        var fields = await db.Current.QuerySql("DESCRIBE copy", CancellationToken.None).ToArrayAsync();
        await Assert.That(fields[1]["column_name"]).IsEqualTo("amount");
        var first = await db.Current.QuerySql("UNPIVOT items ON COLUMNS(['b','a'])", CancellationToken.None).FirstAsync();
        await Assert.That(first["value"]).IsEqualTo(Three);
    }

    /// <summary>Rejects malformed selectors before scanning.</summary>
    /// <param name="projection">Unsupported selection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("* EXCLUDE")]
    [Arguments("* RENAME (a)")]
    [Arguments("* UNKNOWN")]
    [Arguments("COLUMNS('missing')")]
    [Arguments("COLUMNS(nonsense)")]
    [Arguments("COLUMNS([bad])")]
    [Arguments("COLUMNS(['a')")]
    [Arguments("COLUMNS(*) + COLUMNS(['b'])")]
    [Arguments("COLUMNS(*) AS 'bad_\\1'")]
    [Arguments("COLUMNS('(a)') AS 'bad_\\2'")]
    [Arguments("coalesce(UNPACK(a), COLUMNS(*))")]
    public async Task Invalid(string projection)
    {
        var sql = $"SELECT {projection} FROM (VALUES (1,2)) t(a,b)";
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects unknown and ambiguous names.</summary>
    /// <param name="projection">Invalid name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("* RENAME (id AS code)")]
    [Arguments("* REPLACE (1 AS unknown)")]
    public async Task MissingOrAmbiguous(string projection)
    {
        var sql = $"SELECT {projection} FROM (VALUES (1)) a(id) CROSS JOIN (VALUES (2)) b(id)";
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<ArgumentException>();
    }
}
