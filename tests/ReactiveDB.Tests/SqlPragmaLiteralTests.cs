// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that pragma table function recognition respects SQL lexical boundaries.</summary>
public sealed class SqlPragmaLiteralTests
{
    /// <summary>Value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Preserves pragma-looking text inside ordinary string literals, including escaped apostrophes.</summary>
    /// <param name="literal">SQL literal expression.</param>
    /// <param name="expected">Expected decoded value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'FROM pragma_version()'", "FROM pragma_version()")]
    [Arguments("'JOIN pragma_database_list()'", "JOIN pragma_database_list()")]
    [Arguments("'it''s FROM pragma_version() and JOIN pragma_database_list()'", "it's FROM pragma_version() and JOIN pragma_database_list()")]
    public async Task StringLiteralsRemainUnchanged(string literal, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {literal} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(expected);
    }

    /// <summary>Recognizes a real call while leaving literal and comment text alone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedCaseCallWithWhitespaceAndCommentsPreservesLiteral()
    {
        const string sql = "SELECT 'it''s FROM pragma_version() JOIN pragma_database_list()' AS value "
            + "/* FROM pragma_database_list() */ FrOm PrAgMa_VeRsIoN ( ) -- JOIN pragma_version()\n";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("it's FROM pragma_version() JOIN pragma_database_list()");
    }

    /// <summary>Recognizes database listing calls in mixed case without rewriting a literal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedCaseDatabaseListCallPreservesLiteral()
    {
        const string sql = "SELECT 'JOIN pragma_database_list()' AS value FROM PrAgMa_DaTaBaSe_LiSt ( )";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("JOIN pragma_database_list()");
    }

    /// <summary>Recognizes both calls when the database listing appears on the join side.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinRecognizesBothCalls()
    {
        const string sql = "SELECT p.name AS name FROM PrAgMa_VeRsIoN ( ) v "
            + "JOIN PrAgMa_DaTaBaSe_LiSt ( ) p ON 1 = 1";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo(SqlInformation.Catalog);
    }

    /// <summary>A table with a function's name remains addressable without parentheses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SameNamedTableIsNotAFunctionCall()
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE TABLE pragma_version (value VARCHAR); INSERT INTO pragma_version VALUES ('table row')", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT value FROM pragma_version", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo("table row");
    }
}
