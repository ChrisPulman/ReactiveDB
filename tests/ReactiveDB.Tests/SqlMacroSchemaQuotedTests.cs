// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks quoted identifiers in schema qualified macro calls.</summary>
public sealed class SqlMacroSchemaQuotedTests
{
    /// <summary>Checks independently quoted schema and macro identifiers resolve declared macros.</summary>
    /// <param name="call">Qualified macro call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"s\".twice(3)")]
    [Arguments("s.\"twice\"(3)")]
    [Arguments("\"s\".\"twice\"(3)")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuotedScalarCalls(string call) => ReadsAsync(
        "CREATE SCHEMA s; CREATE MACRO s.twice(x) AS x + x",
        $"SELECT {call} AS v",
        "6");

    /// <summary>Only matching qualifier tokens are rewritten, leaving labels, unrelated aliases and strings intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreserveUnrelatedQuoting()
    {
        const string sql = """SELECT "LEAF".i AS "leaf", '"leaf".i', "other".i FROM source AS leaf WHERE "leaf".i > 1""";
        const string expected = """SELECT leaf.i AS "leaf", '"leaf".i', "other".i FROM source AS leaf WHERE leaf.i > 1""";
        await Assert.That(SqlNesting.NormalizeQualifier(sql, "leaf")).IsEqualTo(expected);
        await Assert.That(SqlNesting.NormalizeQualifier(sql, string.Empty)).IsEqualTo(sql);
    }

    /// <summary>Checks quoted table macro leaves and explicit quoted aliases remain usable.</summary>
    /// <param name="query">Query containing a quoted macro identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT rows_after.i FROM \"s\".\"rows_after\"(2) ORDER BY i")]
    [Arguments("SELECT \"leaf\".i FROM s.\"rows_after\"(2) \"leaf\" ORDER BY i")]
    [Arguments("SELECT \"leaf\".i FROM \"s\".rows_after(2) AS \"leaf\" ORDER BY i")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuotedTableCalls(string query) => ReadsAsync(
        "CREATE SCHEMA s; CREATE MACRO s.rows_after(n) AS TABLE SELECT i FROM range(5) AS r(i) WHERE i > n",
        query,
        "3,4");
}
