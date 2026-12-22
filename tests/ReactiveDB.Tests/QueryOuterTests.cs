// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks outer join predicate placement and empty output schemas.</summary>
public sealed class QueryOuterTests
{
    /// <summary>Left join modifier.</summary>
    private const string Left = "LEFT";

    /// <summary>Right join modifier.</summary>
    private const string Right = "RIGHT";

    /// <summary>Full join modifier.</summary>
    private const string Full = "FULL";

    /// <summary>Identifier of the second matched candidate.</summary>
    private const int Second = 2;

    /// <summary>Identifier of the left-only row.</summary>
    private const int Third = 3;

    /// <summary>Identifier of the right-only row.</summary>
    private const int Fourth = 4;

    /// <summary>Column name in DESCRIBE output.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Column type in DESCRIBE output.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Nullability in DESCRIBE output.</summary>
    private const string Nullable = "null";

    /// <summary>ON filters before null extension, while WHERE filters the extended rows.</summary>
    /// <param name="kind">Outer join direction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Left)]
    [Arguments(Right)]
    [Arguments(Full)]
    public async Task OnAndWhereHaveDifferentPreservation(string kind)
    {
        var db = await PrepareAsync();
        var select = $"SELECT l.id AS lid, r.id AS rid FROM lhs l {kind} JOIN rhs r ON l.id = r.id";
        const string order = " ORDER BY lid NULLS LAST, rid NULLS LAST";
        var on = await db.Current.QuerySql($"{select} AND r.flag = 1{order}", CancellationToken.None).ToArrayAsync();
        var where = await db.Current.QuerySql($"{select} WHERE r.flag = 1{order}", CancellationToken.None).ToArrayAsync();
        (int? Left, int? Right)[] onExpected = kind switch
        {
            Left => [(1, 1), (Second, null), (Third, null)],
            Right => [(1, 1), (null, Second), (null, Fourth)],
            _ => [(1, 1), (Second, null), (Third, null), (null, Second), (null, Fourth)],
        };
        (int? Left, int? Right)[] whereExpected = kind == Left ? [(1, 1)] : [(1, 1), (null, Fourth)];
        await AssertRowsAsync(on, onExpected);
        await AssertRowsAsync(where, whereExpected);
    }

    /// <summary>USING and NATURAL joins retain merged names and declared types with empty inputs.</summary>
    /// <param name="kind">Outer join direction.</param>
    /// <param name="natural">Whether to infer the shared key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Left, false)]
    [Arguments(Right, false)]
    [Arguments(Full, false)]
    [Arguments(Left, true)]
    [Arguments(Right, true)]
    [Arguments(Full, true)]
    public async Task EmptyUsingAndNaturalRetainSchema(string kind, bool natural)
    {
        const int fieldsCount = 3;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE a (id INTEGER NOT NULL, left_value VARCHAR NOT NULL)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE b (id INTEGER NOT NULL, right_value BIGINT NOT NULL)", token);
        var query = natural ? $"SELECT * FROM a NATURAL {kind} JOIN b" : $"SELECT * FROM a {kind} JOIN b USING (id)";
        await Assert.That(await db.Current.QuerySql(query, token).ToArrayAsync()).IsEmpty();
        var fields = await db.Current.QuerySql($"DESCRIBE {query}", token).ToArrayAsync();
        await Assert.That(fields.Length).IsEqualTo(fieldsCount);
        string[] names = ["id", "left_value", "right_value"];
        string[] types = ["INTEGER", "VARCHAR", "BIGINT"];
        for (var index = 0; index < fields.Length; index++)
        {
            await Assert.That(fields[index][ColumnName]).IsEqualTo(names[index]);
            await Assert.That(fields[index][ColumnType]).IsEqualTo(types[index]);
        }

        await Assert.That(fields[0][Nullable]).IsEqualTo("NO");
        await Assert.That(fields[1][Nullable]).IsEqualTo(kind is Right or Full ? "YES" : "NO");
        await Assert.That(fields[Second][Nullable]).IsEqualTo(kind is Left or Full ? "YES" : "NO");
    }

    /// <summary>Rejects duplicate aliases and incompatible shared key declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsDuplicateAliasesAndIncompatibleKeys()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE a (id INTEGER)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE b (id VARCHAR[])", token);
        await Assert.That(() => db.Current.QuerySql("SELECT * FROM a x JOIN b x USING (id)", token)).Throws<ArgumentException>();
        await Assert.That(() => db.Current.QuerySql("SELECT * FROM a JOIN b USING (id)", token)).Throws<ArgumentException>();
        await Assert.That(() => db.Current.QuerySql("SELECT * FROM a NATURAL JOIN b", token)).Throws<ArgumentException>();
    }

    /// <summary>Checks both sides of every joined pair.</summary>
    /// <param name="rows">Actual rows.</param>
    /// <param name="expected">Expected ordered pairs.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] rows, (int? Left, int? Right)[] expected)
    {
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["lid"]).IsEqualTo(expected[index].Left);
            await Assert.That(rows[index]["rid"]).IsEqualTo(expected[index].Right);
        }
    }

    /// <summary>Creates matching and unmatched rows on each side.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> PrepareAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE lhs (id INTEGER)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE rhs (id INTEGER, flag INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO lhs VALUES (1), (2), (3)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO rhs VALUES (1, 1), (2, 0), (4, 1)", token);
        return db;
    }
}
