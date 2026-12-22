// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies adjacent string literals around SQL comments.</summary>
public sealed class SqlAdjacentCommentTests
{
    /// <summary>Joins literals separated by line breaks and comment trivia.</summary>
    /// <param name="sql">Source SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'a'\n'b'")]
    [Arguments("'a'\r'b'")]
    [Arguments("'a'\r\n'b'")]
    [Arguments("'a'--x\n'b'")]
    [Arguments("'a'--x\r'b'")]
    [Arguments("'a'--x\r\n'b'")]
    [Arguments("'a'/*x\n/*y*/z*/'b'")]
    [Arguments("'a'/*x\r\n/*y*/z*/'b'")]
    public async Task PreservesNewlineTrivia(string sql)
    {
        var normalized = SqlComments.Normalize(sql);
        await Assert.That(normalized.Length).IsEqualTo(sql.Length);
        await Assert.That(SqlGrammar.ScalarToken.Match(normalized).Value).IsEqualTo(normalized);
        await Assert.That(SqlStringLiteral.Read(normalized)).IsEqualTo("ab");
    }

    /// <summary>Rejects adjacent literal segments separated only by same-line trivia.</summary>
    /// <param name="sql">Invalid source SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'a' 'b'")]
    [Arguments("'a'\t'b'")]
    [Arguments("'a'/* gap */'b'")]
    [Arguments("'a'/* outer /* inner */ end */'b'")]
    public async Task RejectsSameLineGaps(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {sql}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Protects quoted identifiers and escaped quotes from comment scanning.</summary>
    /// <param name="sql">Source SQL.</param>
    /// <param name="expected">Normalized SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"a\"\"--b\" /*x*/", "\"a\"\"--b\"      ")]
    [Arguments("'it''s -- /* fine' --x\n'b'", "'it''s -- /* fine'    \n'b'")]
    [Arguments("\"a' 'b\" --x\r\nselect", "\"a' 'b\"    \r\nselect")]
    public async Task ProtectsQuotedContent(string sql, string expected) =>
        await Assert.That(SqlComments.Normalize(sql)).IsEqualTo(expected);

    /// <summary>Returns the original instance when no trivia requires rewriting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NoOpFastPath()
    {
        const string sql = "SELECT 'a', \"quoted identifier\"";
        await Assert.That(SqlComments.Normalize(sql)).IsSameReferenceAs(sql);
    }
}
