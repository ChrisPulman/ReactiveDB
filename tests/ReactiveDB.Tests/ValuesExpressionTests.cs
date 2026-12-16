// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks constant expression evaluation in VALUES rows.</summary>
public sealed class ValuesExpressionTests
{
    /// <summary>Expected value two.</summary>
    private const int Two = 2;

    /// <summary>Expected value three.</summary>
    private const int Three = 3;

    /// <summary>Expected long length.</summary>
    private const long ThreeLong = 3L;

    /// <summary>Expected value four.</summary>
    private const int Four = 4;

    /// <summary>Expected value five.</summary>
    private const int Five = 5;

    /// <summary>Expected value six.</summary>
    private const int Six = 6;

    /// <summary>Expected value seven.</summary>
    private const int Seven = 7;

    /// <summary>Expected value nine.</summary>
    private const int Nine = 9;

    /// <summary>Expected division result.</summary>
    private const double NineDouble = 9.0;

    /// <summary>Result value column.</summary>
    private const string Value = "value";

    /// <summary>Identifier result column.</summary>
    private const string Id = "id";

    /// <summary>Evaluates arithmetic precedence and parentheses across rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Arithmetic() =>
        GroupingAssertions.CheckAsync("VALUES (1 + 2 * 3, (1 + 2) * 3), (10 - 3, 18 / 2)", [[Seven, Nine], [Seven, NineDouble]]);

    /// <summary>Evaluates scalar functions and nested calls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScalarFunctions() =>
        GroupingAssertions.CheckAsync("VALUES (upper('hello'), length(lower('ABC')), coalesce(NULL, 2 + 3))", [["HELLO", ThreeLong, Five]]);

    /// <summary>Evaluates searched and simple case expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Cases() =>
        GroupingAssertions.CheckAsync("VALUES (CASE WHEN 1 + 1 = 2 THEN 3 + 4 ELSE 0 END, CASE 2 WHEN 1 THEN 'one' WHEN 2 THEN 'two' ELSE 'other' END)", [[Seven, "two"]]);

    /// <summary>Evaluates expressions inside lists and struct fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedFields() =>
        GroupingAssertions.CheckAsync("SELECT a[1], a[2], b['x'] FROM (VALUES ([1 + 2, (2 + 2)], struct_pack(x := 2 * 3))) t(a,b)", [[Three, Four, Six]]);

    /// <summary>Preserves punctuation inside quoted expression arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuotedPunctuation() =>
        GroupingAssertions.CheckAsync("VALUES (coalesce(NULL, 'it''s ), (+ CASE END, ::'), upper('a,b)'))", [["it's ), (+ CASE END, ::", "A,B)"]]);

    /// <summary>Rejects column references and incomplete arithmetic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidExpressions()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "VALUES (missing_column)", "VALUES (missing_column + 1)", "VALUES (1 +)", "VALUES (struct_pack(a := 1" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Bounds list nesting even inside expressions and nested list fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedExpressionDepth()
    {
        const int depth = 129;
        var nested = $"{new string('[', depth)}1{new string(']', depth)}";
        var sql = $"VALUES (coalesce({nested}, []))";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var enclosing = $"{new string('[', depth - 1)}coalesce([1],[]){new string(']', depth - 1)}";
        var nestedSql = $"VALUES ({enclosing})";
        await Assert.That(async () => await new Database().Current.QuerySql(nestedSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Preserves insert defaults and sequence advancement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertDefaultsAndSequences()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE expression_seq", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE expression_entries (id INTEGER, value INTEGER DEFAULT 5)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO expression_entries VALUES (NEXTVAL('expression_seq'), DEFAULT), (NEXTVAL('expression_seq'), DEFAULT), (3 + 1, 2 * 3)", token);
        var rows = await db.Current.QuerySql("SELECT id, value FROM expression_entries ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        await Assert.That(rows[1][Id]).IsEqualTo(Two);
        await Assert.That(rows[0][Value]).IsEqualTo(Five);
        await Assert.That(rows[1][Value]).IsEqualTo(Five);
        await Assert.That(rows[2][Id]).IsEqualTo(Four);
        await Assert.That(rows[2][Value]).IsEqualTo(Six);
    }
}
