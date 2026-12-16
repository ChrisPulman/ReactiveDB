// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks source names and merged columns in join chains.</summary>
public sealed class SqlJoinChainNameTests
{
    /// <summary>Common identifier column.</summary>
    private const string IdColumn = "id";

    /// <summary>Checks merged keys and the original qualified inputs through outer joins.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task UsingKeysRemainQualifiedAndCoalesced()
    {
        const string sql = "SELECT id, a.id AS first_id, b.id AS second_id, c.id AS third_id"
            + " FROM (VALUES (1), (2)) a(id) FULL JOIN (VALUES (2), (3)) b(id) USING (id)"
            + " FULL JOIN (VALUES (3), (4)) c(id) USING (id) ORDER BY id";
        int[] keys = [1, 2, 3, 4];
        int?[] first = [1, 2, null, null];
        int?[] second = [null, 2, 3, null];
        int?[] third = [null, null, 3, 4];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(keys.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][IdColumn]).IsEqualTo(keys[index]);
            await Assert.That(rows[index]["first_id"]).IsEqualTo(first[index]);
            await Assert.That(rows[index]["second_id"]).IsEqualTo(second[index]);
            await Assert.That(rows[index]["third_id"]).IsEqualTo(third[index]);
        }
    }

    /// <summary>Natural joins keep one copy of the common key and expose non-key columns.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task NaturalJoinUsesCommonNameAtEachStep()
    {
        const string sql = "SELECT * FROM (VALUES (1, 'a'), (2, 'b')) a(id, x)"
            + " NATURAL JOIN (VALUES (1, 'c'), (2, 'd')) b(id, y)"
            + " NATURAL JOIN (VALUES (1, 'e')) c(id, z)";
        const int columnCount = 4;
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(columnCount);
        await Assert.That(row[IdColumn]).IsEqualTo(1);
        await Assert.That(row["x"]).IsEqualTo("a");
        await Assert.That(row["y"]).IsEqualTo("c");
        await Assert.That(row["z"]).IsEqualTo("e");
    }

    /// <summary>Qualified stars retain column order and distinct names in a join chain.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task WildcardsKeepSourceBindings()
    {
        const string sql = "SELECT a.*, b.*, c.* FROM (VALUES (1, 'a')) a(id, first_value)"
            + " JOIN (VALUES (1, 'b')) b(id, second_value) ON a.id = b.id"
            + " JOIN (VALUES (1, 'c')) c(id, third_value) ON b.id = c.id";
        const int columnCount = 6;
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(columnCount);
        await Assert.That(row[IdColumn]).IsEqualTo(1);
        await Assert.That(row["id_1"]).IsEqualTo(1);
        await Assert.That(row["id_2"]).IsEqualTo(1);
        await Assert.That(row["first_value"]).IsEqualTo("a");
        await Assert.That(row["second_value"]).IsEqualTo("b");
        await Assert.That(row["third_value"]).IsEqualTo("c");
    }

    /// <summary>Resolves repeated CTE sources under independent correlation names.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ReusedCommonTableExpressionKeepsAliases()
    {
        const string sql = "WITH source AS (SELECT i FROM range(3) t(i))"
            + " SELECT a.i AS first_value, b.i AS second_value, c.i AS third_value FROM source a"
            + " JOIN source b ON a.i = b.i JOIN source c ON b.i = c.i"
            + " WHERE a.i > 0 ORDER BY c.i";
        long[] expected = [1, 2];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["first_value"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["second_value"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["third_value"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Does not interpret words inside string literals as additional joins.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task QuotedJoinKeywordStaysInsidePredicate()
    {
        const string sql = "SELECT a.id FROM (VALUES (1, 'JOIN'), (2, 'other')) a(id, label)"
            + " JOIN (VALUES (1), (2)) b(id) ON a.id = b.id AND a.label = 'JOIN'"
            + " JOIN (VALUES (1)) c(id) ON b.id = c.id";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[IdColumn]).IsEqualTo(1);
    }

    /// <summary>Unqualified duplicate names remain ambiguous after a further join.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task AmbiguousColumnsRequireQualification()
    {
        const string sql = "SELECT id FROM range(2) a(id) JOIN range(2) b(id) ON a.id = b.id"
            + " JOIN range(2) c(other) ON a.id = c.other";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }
}
