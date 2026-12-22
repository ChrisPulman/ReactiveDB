// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collection concatenation declarations and values.</summary>
public sealed class CollectionConcatTests
{
    /// <summary>Expected integer list declaration.</summary>
    private const string IntegerList = "INTEGER[]";

    /// <summary>Preserves the child declaration for an empty table result across concat aliases.</summary>
    /// <param name="function">Concatenation alias.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("list_concat")]
    [Arguments("list_cat")]
    [Arguments("array_concat")]
    [Arguments("array_cat")]
    public async Task EmptyResultRetainsElementType(string function)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE src (a INTEGER[], b INTEGER[2])", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE result AS SELECT {function}(a, b) AS v FROM src WHERE FALSE", token);
        var field = await db.Current.QuerySql("DESCRIBE result", token).SingleAsync();
        await Assert.That(field["column_type"]).IsEqualTo(IntegerList);
    }

    /// <summary>Preserves values and reports the declaration when every input list is null.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullAndPopulatedLists()
    {
        const int second = 2;
        const int third = 3;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE src (a INTEGER[], b INTEGER[])", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO src VALUES (NULL, NULL), ([1, NULL], [2, 3])", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE result AS SELECT list_concat(a,b) AS v FROM src WHERE a IS NULL", token);
        var field = await db.Current.QuerySql("DESCRIBE result", token).SingleAsync();
        await Assert.That(field["column_type"]).IsEqualTo(IntegerList);
        var row = await db.Current.QuerySql("SELECT v FROM result", token).SingleAsync();
        await Assert.That(((IReadOnlyList<object?>)row["v"]!).Count).IsEqualTo(0);
        const string query = "SELECT list_concat([1,NULL],[2,3])[1], list_concat([1,NULL],[2,3])[2], "
            + "list_concat([1,NULL],[2,3])[3], list_concat([1,NULL],[2,3])[4]";
        await GroupingAssertions.CheckAsync(query, [[1, null, second, third]]);
    }

    /// <summary>Falls back when element declarations disagree or an operand type is unknown without evaluating readers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IncompatibleAndUnknownTypesFallBack()
    {
        static object? Never(object _) => throw new InvalidOperationException();
        var integers = SqlDeclaredReader<object>.Bind(Never, IntegerList);
        var strings = SqlDeclaredReader<object>.Bind(Never, "VARCHAR[]");
        var fixedIntegers = SqlDeclaredReader<object>.Bind(Never, "INTEGER[2]");
        Func<object, object?> unknown = Never;
        await Assert.That(SqlListConcat.Declaration([integers, fixedIntegers])).IsEqualTo(IntegerList);
        await Assert.That(SqlListConcat.Declaration([integers, strings])).IsNull();
        await Assert.That(SqlListConcat.Declaration([integers, unknown])).IsNull();
    }

    /// <summary>Leaves the declaration unknown when all operands are untyped null literals.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullLiteralsHaveNoDeclaration()
    {
        var nullLiteral = new SqlLiteralReader<object>(null);
        await Assert.That(SqlListConcat.Declaration<object>([nullLiteral.Read, nullLiteral.Read])).IsNull();
    }
}
