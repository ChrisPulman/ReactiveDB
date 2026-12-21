// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks adjacent string fragments with different literal forms.</summary>
public sealed class SqlAdjacentEscapeTests
{
    /// <summary>Decodes escapes in each escape fragment while preserving ordinary backslashes.</summary>
    /// <param name="literal">Newline-separated SQL fragments.</param>
    /// <param name="expected">The combined value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("E'first\\n'\n'second\\t'", "first\nsecond\\t")]
    [Arguments("'first\\n'\nE'second\\t'", "first\\nsecond\t")]
    [Arguments("E'\\x41'\r\n'\\x42'\ne'\\x43'", "A\\x42C")]
    [Arguments("E'it\\'s'\n' and it''s'", "it's and it's")]
    public async Task EscapesBelongToTheirFragment(string literal, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {literal} AS v", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(expected);
    }

    /// <summary>Rejects implicit adjacency whenever a dollar-quoted literal participates.</summary>
    /// <param name="literal">Adjacent SQL fragments containing a dollar string.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("$$one$$\nE'two'")]
    [Arguments("E'one'\n$$two$$")]
    [Arguments("$tag$one$tag$\r\n' ' ")]
    [Arguments("'one'\n$tag$two$tag$")]
    [Arguments("$a$one$a$\n$b$two$b$")]
    public async Task DollarStringsCannotBeAdjacent(string literal) =>
        await Assert.That(() => SqlComments.Normalize($"SELECT {literal}")).Throws<FormatException>();

    /// <summary>Concatenates dollar, escape, and ordinary strings with explicit operators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitConcatenation()
    {
        const string sql = "SELECT $$raw\\n$$ || E'\\t' || 'ordinary\\n' AS v";
        const string expected = "raw\\n\tordinary\\n";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(expected);
    }
}
