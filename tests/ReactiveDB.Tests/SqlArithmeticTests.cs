// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises arithmetic expressions in SQL projections.</summary>
public sealed class SqlArithmeticTests
{
    /// <summary>Projected result column.</summary>
    private const string ResultColumn = "result";

    /// <summary>The number two.</summary>
    private const int Two = 2;

    /// <summary>The number three.</summary>
    private const int Three = 3;

    /// <summary>The number four.</summary>
    private const int Four = 4;

    /// <summary>The number five.</summary>
    private const int Five = 5;

    /// <summary>The number seven.</summary>
    private const int Seven = 7;

    /// <summary>The number nine.</summary>
    private const int Nine = 9;

    /// <summary>The result of floating-point division.</summary>
    private const double Fraction = 2.5;

    /// <summary>Evaluates integer arithmetic with standard precedence and parentheses.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IntegerOperatorsAndPrecedence()
    {
        const string sql = "SELECT 1 + 2 * 3 AS precedence, (1 + 2) * 3 AS grouped, 9 - 4 AS difference, 7 % 3 AS remainder, 7 // 3 AS quotient";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["precedence"]).IsEqualTo(Seven);
        await Assert.That(rows[0]["grouped"]).IsEqualTo(Nine);
        await Assert.That(rows[0]["difference"]).IsEqualTo(Five);
        await Assert.That(rows[0]["remainder"]).IsEqualTo(1);
        await Assert.That(rows[0]["quotient"]).IsEqualTo(Two);
        await Assert.That(rows[0]["precedence"]).IsTypeOf<int>();
        await Assert.That(rows[0]["quotient"]).IsTypeOf<int>();
    }

    /// <summary>Evaluates division and unary operators.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DivisionAndUnaryOperators()
    {
        const string sql = "SELECT 5 / 2 AS fraction, -(1 + 2) AS negative, +4 AS positive, 5 - -2 AS subtraction";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["fraction"]).IsEqualTo(Fraction);
        await Assert.That(rows[0]["fraction"]).IsTypeOf<double>();
        await Assert.That(rows[0]["negative"]).IsEqualTo(-Three);
        await Assert.That(rows[0]["positive"]).IsEqualTo(Four);
        await Assert.That(rows[0]["subtraction"]).IsEqualTo(Seven);
    }

    /// <summary>Propagates null through binary and unary arithmetic.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullOperandsPropagate()
    {
        const string sql = "SELECT NULL + 1 AS left_null, 1 * NULL AS right_null, -NULL AS unary_null, NULL / 2 AS division_null";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["left_null"]).IsNull();
        await Assert.That(rows[0]["right_null"]).IsNull();
        await Assert.That(rows[0]["unary_null"]).IsNull();
        await Assert.That(rows[0]["division_null"]).IsNull();
    }

    /// <summary>Computes a mapped range column and orders by the projected alias.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RangeColumnArithmeticOrdersByAlias()
    {
        const string sql = "SELECT i * 2 + 1 AS result FROM range(3) AS t(i) ORDER BY result DESC";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[0][ResultColumn]).IsEqualTo((long)Five);
        await Assert.That(rows[1][ResultColumn]).IsEqualTo((long)Three);
        await Assert.That(rows[Two][ResultColumn]).IsEqualTo(1L);
        await Assert.That(rows[0][ResultColumn]).IsTypeOf<long>();
    }

    /// <summary>Checks numeric promotion and nesting with mixed literal types.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MixedNumericTypes()
    {
        const decimal half = 0.5M;
        const string sql = "SELECT ABS(-1.5 + 1) AS a, 1 + 1.5 AS b, 5.0 // 2 AS c, ABS(-5 / 2) + 1 AS d, 1 + (1 / 2) AS e, ABS(-2147483648) AS f;";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0]["a"]).IsEqualTo(half);
        await Assert.That(rows[0]["b"]).IsEqualTo(Two + half);
        await Assert.That(rows[0]["c"]).IsEqualTo(Fraction);
        await Assert.That(rows[0]["d"]).IsEqualTo(Fraction + 1);
        await Assert.That(rows[0]["e"]).IsEqualTo(Fraction - 1);
        await Assert.That(rows[0]["f"]).IsEqualTo(-(long)int.MinValue);
    }

    /// <summary>Promotes single-precision and unsigned inputs from a mapped stream.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MappedNumbers()
    {
        var source = new Table<int, int>(static value => value);
        _ = await source.InsertAsync([1]);
        var columns = new Dictionary<string, Func<int, object?>>
        {
            ["single_value"] = static value => (float)value,
            ["unsigned_value"] = static value => (uint)value,
            ["wide_value"] = static value => (ulong)value,
        };
        const string sql = "SELECT single_value + 1 AS a, 1 + unsigned_value AS b, wide_value * 2 AS c FROM input";
        var row = await source.ReadAsync().QuerySql(sql, columns).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo((double)Two);
        await Assert.That(row["b"]).IsEqualTo((long)Two);
        await Assert.That(row["c"]).IsEqualTo((decimal)Two);
    }

    /// <summary>Checks that a skipped fallback cannot throw.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LazyFallback()
    {
        var rows = await ReadRowsAsync("SELECT COALESCE(NULL, NULL) AS a, COALESCE(1, 1 // 0) AS b, 'from' AS label LIMIT 1");
        await Assert.That(rows[0]["a"]).IsNull();
        await Assert.That(rows[0]["b"]).IsEqualTo(1);
        await Assert.That(rows[0]["label"]).IsEqualTo("from");
    }

    /// <summary>Validates nesting and order bindings.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Boundaries()
    {
        const int depth = 280;
        var deep = $"SELECT {new string('(', depth)}1{new string(')', depth)}";
        await Assert.That(async () => await ReadRowsAsync(deep)).Throws<FormatException>();
        await Assert.That(static async () => await ReadRowsAsync("SELECT 1 AS a ORDER BY unknown")).Throws<ArgumentException>();
    }

    /// <summary>Rejects malformed arithmetic expressions.</summary>
    /// <param name="sql">The malformed query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT 1 + AS value")]
    [Arguments("SELECT (1 + 2 AS value")]
    [Arguments("SELECT 1 * / 2 AS value")]
    [Arguments("SELECT 1 + (2 *) AS value")]
    public async Task InvalidArithmeticThrowsFormatException(string sql) =>
        await Assert.That(async () => await ReadRowsAsync(sql)).Throws<FormatException>();

    /// <summary>Reads query rows from an empty database.</summary>
    /// <param name="sql">The SQL query.</param>
    /// <returns>The query rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
