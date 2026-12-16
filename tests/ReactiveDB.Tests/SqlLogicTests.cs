// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises compound WHERE conditions.</summary>
public sealed class SqlLogicTests
{
    /// <summary>Numeric projection name.</summary>
    private const string ValueName = "Value";

    /// <summary>Second value.</summary>
    private const int Two = 2;

    /// <summary>Third value.</summary>
    private const int Three = 3;

    /// <summary>Predicate input columns.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        [ValueName] = static value => value,
        ["Optional"] = static value => value == Two ? value : null,
        ["Text"] = static value => value switch { 1 => "O'Brien", Two => "ORDER BY", _ => "other" },
    };

    /// <summary>Checks logical precedence, nesting and negation against selected values.</summary>
    /// <param name="condition">The WHERE expression.</param>
    /// <param name="expected">Expected matching values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("Optional IS DISTINCT FROM Value", new[] { 1, 3 })]
    [Arguments("Optional IS NOT DISTINCT FROM NULL", new[] { 1, 3 })]
    [Arguments("TRUE AND NOT FALSE", new[] { 1, 2, 3 })]
    [Arguments("(NULL OR FALSE)", new int[0])]
    [Arguments("(Optional = 2) IS UNKNOWN", new[] { 1, 3 })]
    [Arguments("(Optional = 2) IS NOT UNKNOWN", new[] { 2 })]
    [Arguments("(Optional = 2) IS TRUE", new[] { 2 })]
    [Arguments("(Optional = 2) IS NOT FALSE", new[] { 1, 2, 3 })]
    [Arguments("(Value = 2) IS FALSE", new[] { 1, 3 })]
    [Arguments("NULL IS NOT TRUE", new[] { 1, 2, 3 })]
    [Arguments("TRUE = FALSE", new int[0])]
    [Arguments("Value = 1 OR Value = 2 AND Value = 3", new[] { 1 })]
    [Arguments("(Value = 1 OR Value = 2) AND Value = 2", new[] { 2 })]
    [Arguments("NOT Value = 1 AND Value = 2", new[] { 2 })]
    [Arguments("NOT (Value = 1 OR (Value = 2 AND Value < 3))", new[] { 3 })]
    [Arguments("not not Value = 3 or Value = 1", new[] { 1, 3 })]
    [Arguments("NOT Optional = 2", new int[] { })]
    [Arguments("Optional = NULL OR Value = 1", new[] { 1 })]
    [Arguments("Optional = NULL AND Value = 1", new int[] { })]
    [Arguments("NOT (Optional = NULL OR Value = 1)", new int[] { })]
    [Arguments("NOT (Optional = NULL AND Value = 1)", new[] { 2, 3 })]
    [Arguments("Optional IS NULL OR Optional = 2", new[] { 1, 2, 3 })]
    [Arguments("Optional IS NOT NULL AND NOT Optional <> 2", new[] { 2 })]
    public async Task LogicalPrecedence(string condition, int[] expected)
    {
        var rows = await Rows().QuerySql($"SELECT Value FROM numbers WHERE {condition} ORDER BY Value", Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][ValueName]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks quotes and clause keywords inside string literals.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StringLiterals()
    {
        const string sql = "SELECT Value FROM numbers WHERE Text = 'O''Brien' OR Text = 'ORDER BY' ORDER BY Value DESC";
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][ValueName]).IsEqualTo(Two);
        await Assert.That(rows[1][ValueName]).IsEqualTo(1);
    }

    /// <summary>Rejects malformed logical expressions.</summary>
    /// <param name="condition">The invalid WHERE expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("Value IS MAYBE")]
    [Arguments("Value ! 1")]
    [Arguments("")]
    [Arguments("Value = 1 AND")]
    [Arguments("OR Value = 1")]
    [Arguments("NOT")]
    [Arguments("(Value = 1")]
    [Arguments("Value = 1)")]
    [Arguments("()")]
    [Arguments("Value = 1 Value = 2")]
    [Arguments("Text = 'unterminated")]
    public async Task InvalidConditions(string condition) =>
        await Assert.That(() => Rows().QuerySql($"SELECT * FROM numbers WHERE {condition}", Columns)).Throws<FormatException>();

    /// <summary>Limits recursive expression depth.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BoundedDepth()
    {
        const int depth = 300;
        var query = $"SELECT * FROM numbers WHERE {new string('(', depth)}Value = 1{new string(')', depth)}";
        await Assert.That(() => Rows().QuerySql(query, Columns)).Throws<FormatException>();
    }

    /// <summary>Provides three values.</summary>
    /// <returns>Input stream.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        yield return Two;
        yield return Three;
    }
}
