// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB.Tests;

/// <summary>Exercises the SQLite schema tokenizer and identifier decoder.</summary>
public sealed class SqliteDdlTokensTests
{
    /// <summary>Preserves quoted text, blob literals, punctuation, and numeric exponents while skipping comments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Tokenize_PreservesRawTokens()
    {
        const string sql = "CREATE /* block */ TABLE [a]]b] (\"c\"\"d\" TEXT, `e``f` DEFAULT 'g''h', n -1.25e-3 +.5E+2, b X'AB01', x x'00'); -- end\nnext";
        string[] expected =
        [
            "CREATE", "TABLE", "[a]]b]", "(", "\"c\"\"d\"", "TEXT", ",", "`e``f`", "DEFAULT", "'g''h'", ",", "n", "-", "1.25e-3",
            "+", ".5E+2", ",", "b", "X'AB01'", ",", "x", "x'00'", ")", ";", "next",
        ];
        await Assert.That(SqliteDdlTokens.Tokenize(sql)).IsEquivalentTo(expected);
        await Assert.That(string.Join("|", SqliteDdlTokens.Tokenize(sql))).IsEqualTo(string.Join("|", expected));
    }

    /// <summary>Handles comments, token boundaries, and incomplete numeric exponents.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Tokenize_HandlesBoundaries()
    {
        const string sql = "a-- comment\r\nb/*c*/1e 2E+ 3.4.5 / - . x _é9$ -- trailing";
        string[] expected = ["a", "b", "1", "e", "2", "E", "+", "3.4", ".5", "/", "-", ".", "x", "_é9$"];
        await Assert.That(string.Join("|", SqliteDdlTokens.Tokenize(sql))).IsEqualTo(string.Join("|", expected));
        await Assert.That(SqliteDdlTokens.Tokenize(string.Empty)).IsEmpty();
    }

    /// <summary>Rejects unterminated quoted tokens and block comments.</summary>
    /// <param name="sql">The incomplete input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'unterminated")]
    [Arguments("\"unterminated")]
    [Arguments("`unterminated")]
    [Arguments("[unterminated")]
    [Arguments("X'AB")]
    [Arguments("/* unterminated")]
    [Arguments("/*")]
    public async Task Tokenize_IncompleteInput_Throws(string sql) =>
        await Assert.That(() => SqliteDdlTokens.Tokenize(sql)).Throws<InvalidDataException>();

    /// <summary>Accepts the token limit and rejects the next token.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Tokenize_LimitsTokenCount()
    {
        const int maximumTokens = 65_536;
        var sql = new string(',', maximumTokens);
        await Assert.That(SqliteDdlTokens.Tokenize(sql).Length).IsEqualTo(maximumTokens);
        await Assert.That(() => SqliteDdlTokens.Tokenize($"{sql},")).Throws<InvalidDataException>();
    }

    /// <summary>Decodes bare and quoted identifiers including doubled closing delimiters.</summary>
    /// <param name="token">The source identifier.</param>
    /// <param name="expected">The decoded identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("name_9$", "name_9$")]
    [Arguments("é", "é")]
    [Arguments("'a''b'", "a'b")]
    [Arguments("\"a\"\"b\"", "a\"b")]
    [Arguments("`a``b`", "a`b")]
    [Arguments("[a]]b]", "a]b")]
    public async Task Identifier_Decodes(string token, string expected) =>
        await Assert.That(SqliteDdlTokens.Identifier(token)).IsEqualTo(expected);

    /// <summary>Rejects empty, malformed, and invalid identifiers.</summary>
    /// <param name="token">The invalid identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("''")]
    [Arguments("[]")]
    [Arguments("'unfinished")]
    [Arguments("'a'extra")]
    [Arguments("'a\0b'")]
    [Arguments("1name")]
    [Arguments("bad-name")]
    public async Task Identifier_Invalid_Throws(string token) =>
        await Assert.That(() => SqliteDdlTokens.Identifier(token)).Throws<InvalidDataException>();

    /// <summary>Rejects null input to each entry point.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullInput_Throws()
    {
        await Assert.That(static () => SqliteDdlTokens.Tokenize(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqliteDdlTokens.Identifier(null!)).Throws<ArgumentNullException>();
    }
}
