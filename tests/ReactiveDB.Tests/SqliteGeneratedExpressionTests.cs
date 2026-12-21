// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binding and evaluation of supported generated expressions.</summary>
public sealed class SqliteGeneratedExpressionTests
{
    /// <summary>Operators, literals and deterministic calls evaluate with SQLite storage values.</summary>
    /// <param name="sql">Expression text.</param>
    /// <param name="expected">Expected SQLite storage value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("2 + 3 * 4", 14L)]
    [Arguments("(2 + 3) * 4", 20L)]
    [Arguments("20 - 6 - 3", 11L)]
    [Arguments("18 / 4", 4L)]
    [Arguments("18 % 4", 2L)]
    [Arguments("3 * 5 + 2 * 4 - 1", 22L)]
    [Arguments("1 + 2 * 3 + 4", 11L)]
    [Arguments("null * 5 + 1", null)]
    [Arguments("2 * 0.5 + 1", 2D)]
    [Arguments("3 * 5 + null", null)]
    [Arguments("9223372036854775807 * 2 + 1", 18446744073709551616D)]
    [Arguments("9223372036854775807 * 1 + 1", 9223372036854775808D)]
    [Arguments("(-09223372036854775808 + 1) % 2", -1L)]
    [Arguments("-1e50 % 3", -2D)]
    [Arguments("-(-2 + +3) * 4", -4L)]
    [Arguments(".5 + 1.25e1", 13D)]
    [Arguments("10 / 0", null)]
    [Arguments("NULL + 1", null)]
    [Arguments("'text' || NULL", null)]
    [Arguments("abs(-7) + length('abc')", 10L)]
    [Arguments("upper('Abé') || lower('XY')", "ABéxy")]
    [Arguments("coalesce(NULL, NULL, 'fallback')", "fallback")]
    [Arguments("ifnull(NULL, 4) * 2", 8L)]
    [Arguments("length(NULL)", null)]
    public async Task EvaluatesOperatorsAndLiterals(string sql, object? expected)
    {
        var expression = SqliteGeneratedExpression.Bind(sql, Resolve);
        var row = new SqliteLogicalRow(0, []);
        await Assert.That(expression(row)).IsEqualTo(expected);
    }

    /// <summary>Quoted names resolve to row values and quoted text retains escaped apostrophes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindsQuotedColumnsAndStringLiterals()
    {
        const long first = 10;
        const long second = 3;
        const long expected = 16;
        var row = new SqliteLogicalRow(0, [first, second, "Ada"]);
        var arithmetic = SqliteGeneratedExpression.Bind("\"a value\" + (`b` * 2)", Resolve);
        var escapedName = SqliteGeneratedExpression.Bind("\"a\"\"value\"", Resolve);
        var text = SqliteGeneratedExpression.Bind("'it''s ' || [label]", Resolve);
        await Assert.That(arithmetic(row)).IsEqualTo((object)expected);
        await Assert.That(escapedName(row)).IsEqualTo((object)first);
        await Assert.That(text(row)).IsEqualTo((object)"it's Ada");
    }

    /// <summary>Compiled accessors read each supplied row rather than capturing one value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundExpressionReadsEachRow()
    {
        const long first = 2;
        const long second = 5;
        const long firstExpected = 3;
        const long secondExpected = 6;
        var expression = SqliteGeneratedExpression.Bind("\"a value\" + 1", Resolve);
        await Assert.That(expression(new(0, [first]))).IsEqualTo((object)firstExpected);
        await Assert.That(expression(new(0, [second]))).IsEqualTo((object)secondExpected);
    }

    /// <summary>Resolves fixture column names to their physical values.</summary>
    /// <param name="name">Decoded column name.</param>
    /// <returns>The corresponding accessor.</returns>
    /// <exception cref="InvalidDataException">The column is unknown.</exception>
    private static Func<SqliteLogicalRow, object?> Resolve(string name) => name switch
    {
        "a value" or "a\"value" => static row => row.Values[0],
        "b" => static row => row.Values[1],
        "label" => static row => row.Values[2],
        _ => throw new InvalidDataException($"Unknown column {name}."),
    };
}
