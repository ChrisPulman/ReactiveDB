// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises extended SQL string values and protected statement boundaries.</summary>
public sealed class SqlExtendedLiteralTests
{
    /// <summary>Evaluates dollar strings without interpreting their contents.</summary>
    /// <param name="literal">Literal SQL.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("$$a;'b -- comment /* block */$$", "a;'b -- comment /* block */")]
    [Arguments("$tag$a;'b -- comment /* block */$tag$", "a;'b -- comment /* block */")]
    [Arguments("$Tag$one\ntwo\r\nthree$Tag$", "one\ntwo\r\nthree")]
    [Arguments("$$$$", "")]
    [Arguments("$a$inside $$ and $b$ delimiters$a$", "inside $$ and $b$ delimiters")]
    public async Task DollarValue(string literal, string expected)
    {
        var rows = await new Database().Current.QuerySql("SELECT " + literal + " AS v", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(expected);
    }

    /// <summary>Decodes explicit common escapes and doubled single quotes.</summary>
    /// <param name="literal">Literal SQL.</param>
    /// <param name="expected">Decoded text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(@"E'line\nnext\tend\r'", "line\nnext\tend\r")]
    [Arguments(@"e'back\\slash'", @"back\slash")]
    [Arguments(@"E'it\'s'", "it's")]
    [Arguments(@"E'it''s'", "it's")]
    [Arguments(@"E'\b\f'", "\b\f")]
    public async Task EscapeValue(string literal, string expected)
    {
        var rows = await new Database().Current.QuerySql("SELECT " + literal + " AS v", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo(expected);
    }

    /// <summary>Keeps embedded statement separators and comment markers inside stored values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BatchBoundaries()
    {
        var database = new Database();
        await database.ExecuteBatchAsync(
            "CREATE TABLE literals (v TEXT); INSERT INTO literals VALUES ($q$a;'b -- x\n/* y */$q$); INSERT INTO literals VALUES ($$second;value$$);",
            CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT v FROM literals", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(2);
        await Assert.That(rows[0]["v"]).IsEqualTo("a;'b -- x\n/* y */");
        await Assert.That(rows[1]["v"]).IsEqualTo("second;value");
    }

    /// <summary>Does not bind apparent parameters or split statements inside literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParameterBoundaries()
    {
        var lexer = new SqlParameterLexer(@"SELECT $tag$; $2 @fake ' /*x*/$tag$ AS a, E'it\'s; $3' AS b, $1 AS c");
        var canonical = lexer.Read();
        var names = lexer.GetNames();
        await Assert.That(names.Length).IsEqualTo(1);
        await Assert.That(names[0]).IsEqualTo("1");
        await Assert.That(canonical.Contains("AS c", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Rejects missing or case mismatched dollar delimiters.</summary>
    /// <param name="literal">Malformed SQL literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("$$unclosed")]
    [Arguments("$tag$unclosed")]
    [Arguments("$Tag$value$tag$")]
    [Arguments("$a$value$b$")]
    public async Task MalformedDollar(string literal)
    {
        await Assert.That(() => SqlComments.Normalize("SELECT " + literal)).Throws<FormatException>();
    }
}
