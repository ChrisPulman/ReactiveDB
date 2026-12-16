// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL range and literal-list membership predicates.</summary>
public sealed class SqlMembershipTests
{
    /// <summary>Second value.</summary>
    private const int Two = 2;

    /// <summary>Third value.</summary>
    private const int Three = 3;

    /// <summary>Reflection-free bindings for input values and nulls.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        ["Value"] = static value => value,
        ["Text"] = static value => value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["Optional"] = static value => value == Two ? value : null,
    };

    /// <summary>Checks inclusive boundaries, negation, literal lists, and SQL null behavior.</summary>
    /// <param name="predicate">Predicate to evaluate.</param>
    /// <param name="expected">Expected matching rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("Value BETWEEN 1 AND 2", new[] { 1, 2 })]
    [Arguments("Value NOT BETWEEN 1 AND 2", new[] { 3 })]
    [Arguments("Value between 2 and 2", new[] { 2 })]
    [Arguments("Value BETWEEN 3 AND 1", new int[0])]
    [Arguments("Value IN (1, 3)", new[] { 1, 3 })]
    [Arguments("Value NOT IN (1, 3)", new[] { 2 })]
    [Arguments("Text in ('1', '3')", new[] { 1, 3 })]
    [Arguments("Value IN (2, 2)", new[] { 2 })]
    [Arguments("Optional BETWEEN 1 AND 3", new[] { 2 })]
    [Arguments("Optional NOT BETWEEN 1 AND 3", new int[0])]
    [Arguments("Optional IN (2, 3)", new[] { 2 })]
    [Arguments("Optional NOT IN (1, 3)", new[] { 2 })]
    [Arguments("Value IN (2, NULL)", new[] { 2 })]
    [Arguments("Value NOT IN (2, NULL)", new int[0])]
    [Arguments("Value BETWEEN NULL AND 2", new int[0])]
    [Arguments("Value NOT BETWEEN NULL AND 2", new[] { 3 })]
    [Arguments("Value NOT BETWEEN 2 AND NULL", new[] { 1 })]
    public async Task RangeAndMembershipPredicates(string predicate, int[] expected)
    {
        var rows = await Rows().QuerySql($"SELECT Value FROM numbers WHERE {predicate}", Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["Value"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Rejects incomplete predicates and invalid literal lists.</summary>
    /// <param name="predicate">Malformed predicate.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("Value BETWEEN 1")]
    [Arguments("Value BETWEEN 1 AND")]
    [Arguments("Value BETWEEN AND 2")]
    [Arguments("Value NOT BETWEEN 1 2")]
    [Arguments("Value IN ()")]
    [Arguments("Value IN (1,)")]
    [Arguments("Value IN (,1)")]
    [Arguments("Value IN (1 2)")]
    [Arguments("Value IN (1, 2")]
    [Arguments("Value IN 1, 2")]
    [Arguments("Value NOT IN (1,,2)")]
    public async Task MalformedPredicates(string predicate) =>
        await Assert.That(() => Rows().QuerySql($"SELECT Value FROM numbers WHERE {predicate}", Columns)).Throws<FormatException>();

    /// <summary>Supplies three input values.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        yield return Two;
        yield return Three;
    }
}
