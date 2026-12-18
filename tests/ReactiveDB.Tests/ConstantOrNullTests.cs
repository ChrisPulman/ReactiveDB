// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null-aware scalar evaluation and its result declaration.</summary>
public sealed class ConstantOrNullTests
{
    /// <summary>Wide integer type name.</summary>
    private const string BigInteger = "BIGINT";

    /// <summary>Output column label.</summary>
    private const string Result = "result";

    /// <summary>Checks named expressions, null checks and nested calls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Expressions()
    {
        const int value = 42;
        await GroupingAssertions.CheckAsync(
            "SELECT constant_or_null(42,1) AS present, constant_or_null(42,NULL) AS missing, "
            + "constant_or_null(NULL,1) AS null_value, constant_or_null(42,1,'x',true) AS several, "
            + "constant_or_null(42,1,NULL,2) AS missing_check, constant_or_null(constant_or_null(42,1),2) AS nested",
            [[value, null, null, value, null, value]]);
        await GroupingAssertions.CheckAsync("SELECT constant_or_null(40 + 2, 1)", [[value]]);
    }

    /// <summary>Retains declared types through typed nulls and nested scalar results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Types()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT typeof(constant_or_null(42, NULL)), typeof(constant_or_null(42, NULL::INTEGER)), "
            + "typeof(constant_or_null(NULL::BIGINT, 1)), typeof(constant_or_null(NULL, NULL)), "
            + "typeof(constant_or_null([1,2]::INTEGER[], NULL::INTEGER)), "
            + "typeof(constant_or_null(constant_or_null(NULL::BIGINT, 1), 2))",
            [["\"NULL\"", "INTEGER", BigInteger, "\"NULL\"", "INTEGER[]", BigInteger]]);
        await GroupingAssertions.CheckAsync(
            "SELECT typeof(v) FROM (SELECT constant_or_null(NULL::BIGINT, NULL::INTEGER) AS v) t",
            [[BigInteger]]);
    }

    /// <summary>Materializes the named value across rows with independently nullable checks.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TableRows()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE checks(id INTEGER, a INTEGER, b VARCHAR)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO checks VALUES (1,1,'x'),(2,1,NULL),(3,NULL,'x')", CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT id, constant_or_null(42::BIGINT,a,b) AS result FROM checks ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int rowCount = 3;
        const long value = 42;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][Result]).IsEqualTo(value);
        await Assert.That(rows[1][Result]).IsNull();
        await Assert.That(rows[2][Result]).IsNull();
    }

    /// <summary>Rejects calls without a value and at least one check.</summary>
    /// <param name="sql">Invalid call.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT constant_or_null()")]
    [Arguments("SELECT constant_or_null(1)")]
    public async Task InvalidArity(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Rejects row-dependent and volatile expressions in the first argument.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT constant_or_null(i, 1) FROM range(2) t(i)")]
    [Arguments("SELECT constant_or_null(1 + i, 1) FROM range(2) t(i)")]
    [Arguments("SELECT constant_or_null(random(), 1)")]
    [Arguments("SELECT constant_or_null(age(DATE '2000-01-01'), 1)")]
    [Arguments("SELECT constant_or_null((SELECT 1), 1)")]
    [Arguments("SELECT constant_or_null(sum(i), 1) FROM range(2) t(i)")]
    [Arguments("SELECT constant_or_null([x + i FOR x IN [1]], 1) FROM range(2) t(i)")]
    [Arguments("SELECT constant_or_null(list_transform([1], t -> t.i), 1) FROM range(2) t(i)")]
    [Arguments("SELECT constant_or_null(list_transform([1], x -> constant_or_null(x, 1)), 1)")]
    [Arguments("SELECT list_transform([1], x -> constant_or_null(x, 1))")]
    public async Task NonConstant(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Allows lambda locals introduced inside the constant expression, including nested scopes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConstantLambdas()
    {
        const int two = 2;
        const int four = 4;
        const int nine = 9;
        await GroupingAssertions.CheckAsync(
            "SELECT constant_or_null([x + 1 FOR x IN [1,2]], 1)[1], "
            + "constant_or_null(list_transform([1,2], x -> x * 2), 1)[2], "
            + "constant_or_null([[x+y FOR y IN [3]] FOR x IN [1]], 1)[1][1], "
            + "constant_or_null(list_transform([1], x -> constant_or_null(9, x)), 1)[1]",
            [[two, four, four, nine]]);
    }

    /// <summary>Checks argument evaluation order and dispatch for unrelated functions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Readers()
    {
        var calls = new List<int>();
        const int third = 2;
        List<Func<int, object?>> operands =
        [
            _ =>
            {
                calls.Add(0);
                return 1;
            },
            _ =>
            {
                calls.Add(1);
                return null;
            },
            _ =>
            {
                calls.Add(third);
                return 1;
            },
        ];
        var bound = SqlConstantOrNull.Bind("CONSTANT_OR_NULL", operands)!;
        await Assert.That(calls.Count).IsEqualTo(1);
        await Assert.That(calls[0]).IsEqualTo(0);
        await Assert.That(bound(1)).IsNull();
        await Assert.That(calls.Count).IsEqualTo(third);
        await Assert.That(calls[1]).IsEqualTo(1);
        await Assert.That(SqlConstantOrNull.Bind("OTHER", operands)).IsNull();
    }
}
