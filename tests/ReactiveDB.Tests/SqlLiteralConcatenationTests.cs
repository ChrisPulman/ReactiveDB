// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL newline-separated string literals.</summary>
public sealed class SqlLiteralConcatenationTests
{
    /// <summary>Projected string column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Concatenates strings while preserving escaping and comment boundaries.</summary>
    /// <param name="sql">Input query.</param>
    /// <param name="expected">Concatenated value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'a'\n'b' AS value", "ab")]
    [Arguments("SELECT ''\r\n'café'\r'😀' AS value", "café😀")]
    [Arguments("SELECT 'it'''\n's fine' AS value", "it's fine")]
    [Arguments("SELECT 'a' -- comment\n'b' AS value", "ab")]
    [Arguments("SELECT 'a'/* outer\n/* inner */ */'b' AS value", "ab")]
    [Arguments("SELECT UPPER('a'\n'b') AS value", "AB")]
    [Arguments("SELECT value FROM (VALUES ('a'\n'b')) t(value)", "ab")]
    [Arguments("SELECT 'a\\n'\n'--/*' AS value", "a\\n--/*")]
    [Arguments("SELECT ''\n'' AS value", "")]
    [Arguments("SELECT ['a'\n'b'][1] AS value", "ab")]
    [Arguments("SELECT 'a'\n'b' AS value WHERE 'a'\n'b' = 'ab'", "ab")]
    [Arguments("WITH RECURSIVE t(value) AS (SELECT 'a'\n'b' UNION ALL SELECT value FROM t WHERE FALSE) SELECT * FROM t", "ab")]
    public async Task Concatenates(string sql, string expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(expected);
    }

    /// <summary>Rejects malformed segments and separators lacking a newline.</summary>
    /// <param name="sql">Invalid input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'a' 'b' AS value")]
    [Arguments("SELECT 'a'/* gap */'b' AS value")]
    [Arguments("SELECT 'a'\n'unfinished")]
    [Arguments("SELECT 'a'/* unclosed\n'b'")]
    public async Task RejectsMalformed(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Preserves source positions and both newline forms during normalization.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesOffsets()
    {
        const string sql = "'a'/*\r\nx*/'b', tail";
        var normalized = SqlComments.Normalize(sql);
        await Assert.That(normalized).IsEqualTo("'a'  \r\n   'b', tail");
        await Assert.That(normalized.Length).IsEqualTo(sql.Length);
        var match = SqlGrammar.ScalarToken.Match(normalized);
        await Assert.That(match.Value).IsEqualTo(normalized[..sql.IndexOf(',', StringComparison.Ordinal)]);
        await Assert.That(SqlStringLiteral.Read("'a''b'")).IsEqualTo("a'b");
        await Assert.That(SqlStringLiteral.Read("'a'\n'b''c'\r''")).IsEqualTo("ab'c");
    }

    /// <summary>Uses concatenated defaults and direct VALUES insertion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesConcatenatedLiterals()
    {
        var database = new Database();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE strings (id INTEGER, value VARCHAR DEFAULT 'de'\n'fault')", token);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO strings (id) VALUES (1)", token);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO strings VALUES (2, 'in'\n'put')", token);
            },
            CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT value FROM strings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("default");
        await Assert.That(rows[1][ValueColumn]).IsEqualTo("input");
    }
}
