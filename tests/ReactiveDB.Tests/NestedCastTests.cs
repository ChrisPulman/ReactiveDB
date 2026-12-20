// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive composite conversions and whole-value tolerance.</summary>
public sealed class NestedCastTests
{
    /// <summary>Result column label.</summary>
    private const string ValueColumn = "value";

    /// <summary>Converts map lists and fixed arrays through both cast syntaxes.</summary>
    /// <param name="expression">Composite cast expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CAST([MAP(['1'], ['2'])] AS MAP(INTEGER, INTEGER)[])")]
    [Arguments("([MAP(['1'], ['2'])]::MAP(INTEGER, INTEGER)[1])")]
    [Arguments("TRY_CAST([MAP(['1'], ['2'])] AS MAP(INTEGER, INTEGER)[])")]
    public async Task MapCollections(string expression)
    {
        var row = await new Database().Current.QuerySql($"SELECT MAP_EXTRACT_VALUE(({expression})[1], 1) AS value", CancellationToken.None).SingleAsync();
        const int expected = 2;
        await Assert.That(row[ValueColumn]).IsEqualTo(expected);
    }

    /// <summary>Nulls the entire composite on any failed child conversion.</summary>
    /// <param name="input">Input expression.</param>
    /// <param name="type">Target declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("STRUCT_PACK(a := 'bad')", "STRUCT(a INTEGER)")]
    [Arguments("STRUCT_PACK(a := ['1', 'bad'])", "STRUCT(a INTEGER[])")]
    [Arguments("STRUCT_PACK(a := MAP(['1'], ['bad']))", "STRUCT(a MAP(INTEGER, INTEGER))")]
    [Arguments("[STRUCT_PACK(a := '1'), STRUCT_PACK(a := 'bad')]", "STRUCT(a INTEGER)[]")]
    [Arguments("MAP(['1'], [STRUCT_PACK(a := 'bad')])", "MAP(INTEGER, STRUCT(a INTEGER))")]
    [Arguments("MAP(['1', '01'], [1, 2])", "MAP(INTEGER, INTEGER)")]
    [Arguments("[MAP(['1'], ['bad'])]", "MAP(INTEGER, INTEGER)[]")]
    [Arguments("[MAP(['1'], ['2'])]", "MAP(INTEGER, INTEGER)[2]")]
    [Arguments("STRUCT_PACK(b := '1')", "STRUCT(a INTEGER)")]
    [Arguments("1", "STRUCT(a INTEGER)")]
    public async Task WholeValueTolerance(string input, string type)
    {
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql($"SELECT TRY_CAST({input} AS {type}) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsNull();
        await Assert.That(async () => await snapshot.QuerySql($"SELECT CAST({input} AS {type}) AS value", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Keeps null fields, successful conversions, and expandable struct metadata.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StructFields()
    {
        const string sql = "SELECT item.a AS a, item.b AS b FROM (SELECT TRY_CAST(STRUCT_PACK(a := '2', b := NULL) AS STRUCT(a INTEGER, b INTEGER)) AS item) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int expected = 2;
        await Assert.That(row["a"]).IsEqualTo(expected);
        await Assert.That(row["b"]).IsNull();
    }

    /// <summary>Converts multiple composite levels while preserving null collection entries.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecursiveCollections()
    {
        const string sql = "SELECT MAP_EXTRACT_VALUE(items[1][2], 1)['a'] AS value, items[1][1] AS missing "
            + "FROM (SELECT CAST([[NULL, MAP(['1'], [STRUCT_PACK(a := '2')])]] AS MAP(INTEGER, STRUCT(a INTEGER))[][]) AS items) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int expected = 2;
        await Assert.That(row[ValueColumn]).IsEqualTo(expected);
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Preserves composite declarations even when tolerant conversion returns null.</summary>
    /// <param name="declaration">Target type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("STRUCT(a INTEGER)")]
    [Arguments("MAP(INTEGER, INTEGER)[]")]
    [Arguments("MAP(INTEGER, INTEGER)[2]")]
    public async Task DeclaredSchema(string declaration)
    {
        var row = await new Database().Current.QuerySql($"DESCRIBE SELECT TRY_CAST(NULL AS {declaration}) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(declaration);
    }

    /// <summary>Does not absorb failures raised while evaluating the source expression.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SourceFailures() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT TRY_CAST(CAST('bad' AS INTEGER) AS STRUCT(a INTEGER)) AS value",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Rejects malformed composite declarations at binding time.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidTarget() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT TRY_CAST(NULL AS MAP(INTEGER, INTEGER",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
