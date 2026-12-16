// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises uncorrelated SQL subquery predicates.</summary>
public sealed class MembershipSubqueryTests
{
    /// <summary>The second input value.</summary>
    private const int Two = 2;

    /// <summary>The third input value.</summary>
    private const int Three = 3;

    /// <summary>Maps the input stream to SQL columns.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        ["Value"] = static value => value,
        ["Optional"] = static value => value == Two ? value : null,
    };

    /// <summary>Checks membership, empty inputs, and null propagation in both operands.</summary>
    /// <param name="predicate">Predicate applied to the input.</param>
    /// <param name="expected">Expected matching values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("Value IN (SELECT Value FROM numbers WHERE Value < 3)", new[] { 1, 2 })]
    [Arguments("Value NOT IN (SELECT Value FROM numbers WHERE Value < 3)", new[] { 3 })]
    [Arguments("Value IN (SELECT Optional FROM numbers WHERE Value >= 2)", new[] { 2 })]
    [Arguments("Value NOT IN (SELECT Optional FROM numbers WHERE Value >= 2)", new int[0])]
    [Arguments("Optional IN (SELECT Value FROM numbers)", new[] { 2 })]
    [Arguments("Optional NOT IN (SELECT Value FROM numbers WHERE Value = 1)", new[] { 2 })]
    [Arguments("Optional IN (SELECT Value FROM numbers WHERE Value > 3)", new int[0])]
    [Arguments("Optional NOT IN (SELECT Value FROM numbers WHERE Value > 3)", new[] { 1, 2, 3 })]
    [Arguments("EXISTS (SELECT Optional, Value FROM numbers WHERE Value = 1)", new[] { 1, 2, 3 })]
    [Arguments("NOT EXISTS (SELECT Optional, Value FROM numbers WHERE Value = 1)", new int[0])]
    [Arguments("EXISTS (SELECT Optional, Value FROM numbers WHERE Value > 3)", new int[0])]
    [Arguments("NOT EXISTS (SELECT Optional, Value FROM numbers WHERE Value > 3)", new[] { 1, 2, 3 })]
    [Arguments("Value > ANY (SELECT Value FROM numbers WHERE Value < 3)", new[] { 2, 3 })]
    [Arguments("Value > SOME (SELECT Value FROM numbers WHERE Value < 3)", new[] { 2, 3 })]
    [Arguments("Value > ALL (SELECT Value FROM numbers WHERE Value < 3)", new[] { 3 })]
    [Arguments("Value = ANY (SELECT Optional FROM numbers WHERE Value >= 2)", new[] { 2 })]
    [Arguments("Value <> ALL (SELECT Optional FROM numbers WHERE Value >= 2)", new int[0])]
    [Arguments("Optional = ANY (SELECT Value FROM numbers WHERE Value > 3)", new int[0])]
    [Arguments("Optional = ALL (SELECT Value FROM numbers WHERE Value > 3)", new[] { 1, 2, 3 })]
    public async Task AssertMatches(string predicate, int[] expected)
    {
        var rows = await Rows().QuerySql($"SELECT Value FROM numbers WHERE {predicate}", Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["Value"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Supplies three input values.</summary>
    /// <returns>The input stream.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        yield return Two;
        yield return Three;
    }
}
