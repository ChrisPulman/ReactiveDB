// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binding-time expression name inspection.</summary>
public sealed class AliasFunctionTests
{
    /// <summary>Checks explicit labels and generated names without operand evaluation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Names()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT alias(42 + 1) AS result, concat(alias(42+1)) AS nested, alias(NULL), alias(CAST('bad' AS INTEGER)), typeof(alias(NULL))",
            [["result", "(42 + 1)", "NULL", "CAST('bad' AS INTEGER)", "VARCHAR"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT concat(alias((42+1)*2)), concat(alias(1+2*3)), concat(alias([1,2])), concat(alias(upper('x')))",
            [["((42 + 1) * 2)", "(1 + (2 * 3))", "[1,2]", "upper('x')"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT alias(i), concat(alias(t.i)), concat(alias(i*2)) FROM (VALUES (NULL),(10)) t(i)",
            [["i", "i", "(i * 2)"], ["i", "i", "(i * 2)"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT alias(renamed) FROM (SELECT 1 AS renamed) t",
            [["renamed"]]);
    }

    /// <summary>Preserves generated arithmetic labels and function nesting.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GeneratedNames()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT alias (1) AS spaced, concat(alias(1*-2)), concat(alias(8-3-1)), concat(alias((1))), concat(alias(alias(1))), 1 || alias(2)",
            [["spaced", "(1 * -2)", "((8 - 3) - 1)", "1", "alias(1)", "12"]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT alias(missing)", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Checks scalar labels, literal FROM text and mixed-case relation syntax.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ProjectionSourceDetection()
    {
        await GroupingAssertions.CheckAsync("SELECT alias(1) AS scalar_label, concat(alias(2+3))", [["scalar_label", "(2 + 3)"]]);
        await GroupingAssertions.CheckAsync("SELECT 'FROM' AS marker, alias(1) AS label", [["FROM", "label"]]);
        await GroupingAssertions.CheckAsync("SELECT i, alias(i) fRoM range(1) t(i)", [[0L, "i"]]);
    }

    /// <summary>Bounds generated name recursion and preserves operators inside strings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BoundedNames()
    {
        const int excessiveDepth = 257;
        var nested = $"{new string('(', excessiveDepth)}1{new string(')', excessiveDepth)}";
        await Assert.That(() => SqlAlias.Name(nested)).Throws<FormatException>();
        await Assert.That(static () => SqlAlias.Name(string.Empty)).Throws<ArgumentException>();
        await GroupingAssertions.CheckAsync(
            "SELECT concat(alias('a+b')), concat(alias('a''*b')), concat(alias('a+b'||'c*d'))",
            [["'a+b'", "'a''*b'", "('a+b' || 'c*d')"]]);
    }

    /// <summary>Retains explicit labels in grouped and window projections.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ProjectionContexts()
    {
        const long pair = 2;
        const string label = "label";
        await GroupingAssertions.CheckAsync(
            "SELECT alias(i) AS label, count(*) FROM (VALUES (1),(1)) t(i) GROUP BY i",
            [[label, pair]]);
        await GroupingAssertions.CheckAsync(
            "SELECT alias(i) AS label, row_number() OVER () AS n FROM (VALUES (1)) t(i)",
            [[label, 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT alias(row_number() OVER ()) AS label FROM (VALUES (1)) t(i)",
            [[label]]);
    }

    /// <summary>Rejects missing and multiple arguments.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT alias()")]
    [Arguments("SELECT alias(1,2)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
