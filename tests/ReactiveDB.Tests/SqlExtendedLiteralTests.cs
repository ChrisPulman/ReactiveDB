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
        var rows = await new Database().Current.QuerySql($"SELECT {literal} AS v", CancellationToken.None).ToArrayAsync();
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
    [Arguments("E'it''s'", "it's")]
    [Arguments(@"E'\a\c\g\p\s\w\z\8\A\V'", "acgpswz8AV")]
    [Arguments(@"E'\b\f'", "\b\f")]
    [Arguments(@"E'\x41\101\u00E9\U0001F642'", "AAé🙂")]
    [Arguments(@"E'\1q\12z\047'", "\u0001q\nz'")]
    [Arguments(@"E'\x27; /* test */ \u0027'", "'; /* test */ '")]
    public async Task EscapeValue(string literal, string expected)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {literal} AS v", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo(expected);
    }

    /// <summary>Keeps embedded statement separators and comment markers inside stored values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BatchBoundaries()
    {
        var database = new Database();
        const int count = 2;
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE literals (v TEXT); INSERT INTO literals VALUES ($q$a;'b -- x\n/* y */$q$); INSERT INTO literals VALUES ($$second;value$$);",
            CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT v FROM literals", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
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

    /// <summary>Rejects mismatched delimiters, implicit dollar concatenation and invalid escapes.</summary>
    /// <param name="literal">Malformed SQL literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("$$unclosed")]
    [Arguments("$$a$$$$b$$")]
    [Arguments("$tag$unclosed")]
    [Arguments("$Tag$value$tag$")]
    [Arguments("$a$value$b$")]
    [Arguments("$$one$$\n$$two$$")]
    [Arguments("$$one$$ /* gap */ 'two'")]
    [Arguments("'one' /* gap */ $$two$$")]
    [Arguments("E'abc")]
    [Arguments(@"E'abc\")]
    [Arguments(@"E'\777'")]
    [Arguments(@"E'\7")]
    [Arguments(@"E'\1/")]
    [Arguments(@"E'\12")]
    [Arguments(@"E'\1''")]
    [Arguments(@"E'\xZ1'")]
    [Arguments(@"E'\uD800'")]
    [Arguments(@"E'\U00110000'")]
    [Arguments(@"E'\u0")]
    public async Task MalformedLiteral(string literal) =>
        await Assert.That(() => SqlComments.Normalize($"SELECT {literal}")).Throws<FormatException>();

    /// <summary>Comments and identifiers must remain inert, including nested comments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProtectedSyntax()
    {
        const string sql = "/* outer /* $bad */ $q$ */ SELECT 'E''text $', \"a$tag$\", $ok$'quote'$ok$ -- E'bad";
        var canonical = SqlComments.Normalize(sql);
        await Assert.That(canonical.Trim()).IsEqualTo("SELECT 'E''text $', \"a$tag$\", '''quote'''");
        await Assert.That(SqlComments.Normalize(canonical)).IsEqualTo(canonical);
        await Assert.That(SqlComments.Normalize("$$body$$")).IsEqualTo("'body'");
        const string unchanged = "SELECT rate$tag$,$1,_E'ignored',x$1";
        await Assert.That(SqlComments.Normalize(unchanged)).IsSameReferenceAs(unchanged);
        await Assert.That(static () => SqlParameters.Prepare("SELECT $$one; two$$; SELECT 3")).Throws<FormatException>();
        var template = SqlParameters.Prepare("SELECT $$; ? $1$$ AS label, ? AS id");
        var row = await template.Bind(1).Query(new Database().Current, CancellationToken.None).SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("; ? $1");
        await Assert.That(row["id"]).IsEqualTo(1);
    }

    /// <summary>Keeps literals intact across registration, assignment and execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionBoundaries()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET VARIABLE label = $msg$it's; -- ?$msg$ /* tail */", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("PREPARE echo AS SELECT $$?; $2$$ AS raw, $1 AS value, getvariable('label') AS label", CancellationToken.None);
        var row = await database.Current.QuerySql(@"EXECUTE echo(E'you\'re; /* ok */')", CancellationToken.None).SingleAsync();
        await Assert.That(row["raw"]).IsEqualTo("?; $2");
        await Assert.That(row["value"]).IsEqualTo("you're; /* ok */");
        await Assert.That(row["label"]).IsEqualTo("it's; -- ?");
    }
}
