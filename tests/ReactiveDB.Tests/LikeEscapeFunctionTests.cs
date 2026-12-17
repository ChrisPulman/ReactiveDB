// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar pattern matching with custom escapes.</summary>
public sealed class LikeEscapeFunctionTests
{
    /// <summary>Evaluates all variants and SQL null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MatchesAndNulls()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT like_escape('a%c','a!%c','!'), like_escape('abc','a!%c','!'), "
            + "not_like_escape('abc','a!%c','!'), not_like_escape('a%c','a!%c','!'), "
            + "ilike_escape('A_C','a!_c','!'), ilike_escape('ABC','a!_c','!'), "
            + "not_ilike_escape('ABC','a!_c','!'), not_ilike_escape('A_C','a!_c','!'), "
            + "like_escape('a!c','a!!c','!'), like_escape('a%c','a😀%c','😀'), like_escape('abc','a%','')",
            [[true, false, true, false, true, false, true, false, true, true, true]]);
        await GroupingAssertions.CheckAsync(
            "SELECT like_escape(NULL,'%','!'), like_escape('a',NULL,'!'), like_escape('a','%',NULL), "
            + "not_like_escape(NULL,'%','!'), ilike_escape('a',NULL,'!'), not_ilike_escape('a','%',NULL)",
            [[null, null, null, null, null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT like_escape(v,p,e), not_ilike_escape(v,p,e) FROM (VALUES ('a%c','a!%c','!'), ('ABC','a%','!')) t(v,p,e)",
            [[true, false], [false, false]]);
    }

    /// <summary>Rejects invalid argument counts.</summary>
    /// <param name="expression">Invalid function call.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("like_escape('a','a')")]
    [Arguments("not_like_escape('a','a','!','!')")]
    [Arguments("ilike_escape('a')")]
    [Arguments("not_ilike_escape()")]
    public async Task InvalidArity(string expression) =>
        await Assert.That(() => new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None)).Throws<FormatException>();

    /// <summary>Rejects invalid escape values and trailing escapes.</summary>
    /// <param name="expression">Invalid function call.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("like_escape('abc','abc','xy')")]
    [Arguments("like_escape('abc','abc!','!')")]
    public async Task InvalidEscape(string expression) =>
        await Assert.That(async () =>
        {
            await foreach (var row in new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<FormatException>();
}
