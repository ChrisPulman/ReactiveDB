// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Checks the division of SQL into tokens and statements.</summary>
public sealed class CodeScannerTests
{
    /// <summary>Text with every kind of token and quotes over several lines.</summary>
    private const string Sample = """"
        SELECT "a ""b""", count(*) AS n, 'it''s
        two', E'\'x', $$ ; '
        $$, $tag$ $$ ; $tag$, 1.5e-3, 0x1F -- end ; '
        FROM t /* one /* nested */ ; */ WHERE a <= $name AND b::INTEGER = 1;
        SELECT `c`, [d], @e, :f, ?, # g
        """";

    /// <summary>Lines read one after the other give the same tokens as the whole text.</summary>
    /// <param name="language">Language.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(CodeLanguage.Native))]
    [Arguments(nameof(CodeLanguage.Sqlite))]
    [Arguments(nameof(CodeLanguage.PostgreSql))]
    [Arguments(nameof(CodeLanguage.MySql))]
    [Arguments(nameof(CodeLanguage.SqlServer))]
    public async Task LinesEqualTheWhole(string language)
    {
        var syntax = Syntax(language);
        await Assert.That(Lines(syntax)).IsEqualTo(Whole(syntax));
        var covered = new char[Sample.Length];
        foreach (var token in Tokens(syntax, Sample))
        {
            await Assert.That(covered.AsSpan(token.Start, token.Length).ContainsAnyExcept('\0')).IsFalse();
            covered.AsSpan(token.Start, token.Length).Fill('x');
        }

        for (var index = 0; index < Sample.Length; index++)
        {
            await Assert.That(covered[index] is not '\0' || char.IsWhiteSpace(Sample[index])).IsTrue();
        }
    }

    /// <summary>Tokens have the kinds that decide their colors.</summary>
    /// <param name="language">Language.</param>
    /// <param name="sql">Text.</param>
    /// <param name="expected">Kinds and texts.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(CodeLanguage.Native), "SELECT sum(a) FROM b", "Keyword:SELECT Function:sum Symbol:( Word:a Symbol:) Keyword:FROM Word:b")]
    [Arguments(nameof(CodeLanguage.Native), "a.sum, $1 -- x", "Word:a Symbol:. Word:sum Symbol:, Parameter:$1 Comment:-- x")]
    [Arguments(nameof(CodeLanguage.Native), "INTO s.a(b) SELECT c(d)", "Keyword:INTO Word:s Symbol:. Word:a Symbol:( Word:b Symbol:) Keyword:SELECT Function:c Symbol:( Word:d Symbol:)")]
    [Arguments(nameof(CodeLanguage.PostgreSql), "a::text = :b", "Word:a Symbol::: Type:text Symbol:= Parameter::b")]
    [Arguments(nameof(CodeLanguage.MySql), "`a b` # c", "Name:`a b` Comment:# c")]
    [Arguments(nameof(CodeLanguage.SqlServer), "[a]]b] + N'x'", "Name:[a]]b] Symbol:+ Text:N'x'")]
    [Arguments(nameof(CodeLanguage.Sqlite), "X'01' ?1 @x", "Text:X'01' Parameter:?1 Parameter:@x")]
    public async Task KindsOfTokens(string language, string sql, string expected) =>
        await Assert.That(string.Join(' ', Tokens(Syntax(language), sql).ConvertAll(token => $"{token.Kind}:{token.In(sql)}"))).IsEqualTo(expected);

    /// <summary>Statements end where the engine or server ends them.</summary>
    /// <param name="language">Language.</param>
    /// <param name="sql">Script.</param>
    /// <param name="count">Expected number of statements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(CodeLanguage.Native), "SELECT ';'; -- a;\nSELECT 2;", 2)]
    [Arguments(nameof(CodeLanguage.Native), ";;\n", 0)]
    [Arguments(nameof(CodeLanguage.Sqlite), "CREATE TRIGGER t AFTER INSERT ON a BEGIN UPDATE b SET c = CASE WHEN 1 THEN 2 END; DELETE FROM d; END; SELECT 1", 2)]
    [Arguments(nameof(CodeLanguage.PostgreSql), "CREATE FUNCTION f() RETURNS int AS $$ BEGIN RETURN 1; END; $$ LANGUAGE plpgsql; SELECT 1", 2)]
    [Arguments(nameof(CodeLanguage.MySql), "CREATE PROCEDURE p() BEGIN SELECT 1; IF 1 THEN SELECT 2; END IF; END; SELECT 1", 2)]
    [Arguments(nameof(CodeLanguage.SqlServer), "SELECT 1\nGO\nSELECT 2; SELECT 3\nGO", 3)]
    public async Task DividesStatements(string language, string sql, int count) =>
        await Assert.That(CodeStatements.Split(Syntax(language), sql).Count).IsEqualTo(count);

    /// <summary>The caret belongs to the statement before it on the same line, or to the next one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsStatementAtCaret()
    {
        const string script = "SELECT 1;\n\nSELECT 2;  SELECT 3";
        var statements = CodeStatements.Split(CodeSyntax.Native, script);
        await Assert.That(Find("SELECT 1;".Length)).IsEqualTo("SELECT 1;");
        await Assert.That(Find("SELECT 1;\n\nSEL".Length)).IsEqualTo("SELECT 2;");
        await Assert.That(Find(script.Length)).IsEqualTo("SELECT 3");

        string Find(int offset) => CodeStatements.At(statements, offset, script) is { } found ? script[found.Start..found.End] : string.Empty;
    }

    /// <summary>Returns the rules of a language.</summary>
    /// <param name="language">Language.</param>
    /// <returns>The rules.</returns>
    internal static CodeSyntax Syntax(string language) => Enum.Parse<CodeLanguage>(language) switch
    {
        CodeLanguage.Native => CodeSyntax.Native,
        CodeLanguage.Sqlite => CodeSyntax.Sqlite,
        CodeLanguage.PostgreSql => CodeSyntax.PostgreSql,
        CodeLanguage.MySql => CodeSyntax.MySql,
        CodeLanguage.SqlServer => CodeSyntax.SqlServer,
        _ => CodeSyntax.Plain,
    };

    /// <summary>Reads every token.</summary>
    /// <param name="syntax">Rules.</param>
    /// <param name="sql">Text.</param>
    /// <returns>The tokens.</returns>
    private static List<CodeToken> Tokens(CodeSyntax syntax, string sql)
    {
        var tokens = new List<CodeToken>();
        var scanner = new CodeScanner(syntax, sql);
        while (scanner.MoveNext())
        {
            tokens.Add(scanner.Current);
        }

        return tokens;
    }

    /// <summary>Describes the characters of the sample after reading it as a whole.</summary>
    /// <param name="syntax">Rules.</param>
    /// <returns>Kind of each character.</returns>
    private static string Whole(CodeSyntax syntax)
    {
        var kinds = new string(' ', Sample.Length).ToCharArray();
        foreach (var token in Tokens(syntax, Sample))
        {
            kinds.AsSpan(token.Start, token.Length).Fill((char)('a' + (int)token.Kind));
        }

        return Normalize(kinds);
    }

    /// <summary>Describes the characters of the sample after reading each line.</summary>
    /// <param name="syntax">Rules.</param>
    /// <returns>Kind of each character.</returns>
    private static string Lines(CodeSyntax syntax)
    {
        var kinds = new string(' ', Sample.Length).ToCharArray();
        var (state, offset) = (0, 0);
        foreach (var line in Sample.Split('\n'))
        {
            var scanner = new CodeScanner(syntax, line, state);
            while (scanner.MoveNext())
            {
                kinds.AsSpan(offset + scanner.Current.Start, scanner.Current.Length).Fill((char)('a' + (int)scanner.Current.Kind));
            }

            state = scanner.State;
            offset += line.Length + 1;
        }

        return Normalize(kinds);
    }

    /// <summary>Removes the kinds of line breaks and spaces, which only the whole text contains.</summary>
    /// <param name="kinds">Kinds.</param>
    /// <returns>The other kinds.</returns>
    private static string Normalize(char[] kinds)
    {
        for (var index = 0; index < kinds.Length; index++)
        {
            kinds[index] = char.IsWhiteSpace(Sample[index]) ? ' ' : kinds[index];
        }

        return new(kinds);
    }
}
