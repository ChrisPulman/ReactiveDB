// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks tagged-union conditional promotion and lazy evaluation.</summary>
public sealed class TaggedConditionalTests
{
    /// <summary>Expected declaration combining both alternatives.</summary>
    private const string MergedType = "UNION(i INTEGER, s VARCHAR)";

    /// <summary>Column containing the result declaration.</summary>
    private const string Kind = "kind";

    /// <summary>Distinct tags survive either selected branch and appear in the common declaration.</summary>
    /// <param name="expression">Conditional union expression.</param>
    /// <param name="tag">Expected active tag.</param>
    /// <param name="number">Expected integer member.</param>
    /// <param name="text">Expected text member.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN UNION_VALUE(i := 1) ELSE UNION_VALUE(s := 'text') END", "i", 1, null)]
    [Arguments("CASE WHEN FALSE THEN UNION_VALUE(i := 1) ELSE UNION_VALUE(s := 'text') END", "s", null, "text")]
    [Arguments("IF(TRUE, UNION_VALUE(i := 1), UNION_VALUE(s := 'text'))", "i", 1, null)]
    [Arguments("IF(FALSE, UNION_VALUE(i := 1), UNION_VALUE(s := 'text'))", "s", null, "text")]
    [Arguments("COALESCE(UNION_VALUE(i := 1), UNION_VALUE(s := 'text'))", "i", 1, null)]
    [Arguments("COALESCE(NULL::UNION(i INTEGER), UNION_VALUE(s := 'text'))", "s", null, "text")]
    public async Task MergeDistinctTags(string expression, string tag, int? number, string? text)
    {
        var database = new Database();
        var sql = $"SELECT UNION_TAG(item) AS tag, UNION_EXTRACT(item, 'i') AS n, UNION_EXTRACT(item, 's') AS s, typeof(item) AS kind FROM (SELECT {expression} AS item) t";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["tag"]).IsEqualTo(tag);
        await Assert.That(row["n"]).IsEqualTo(number);
        await Assert.That(row["s"]).IsEqualTo(text);
        await Assert.That(row[Kind]).IsEqualTo(MergedType);
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS item WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(MergedType);
    }

    /// <summary>Shared tag payloads widen recursively through structs and lists.</summary>
    /// <param name="template">Conditional expression template.</param>
    /// <param name="expected">Expected widened element.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN {0} ELSE {1} END", 1L)]
    [Arguments("CASE WHEN FALSE THEN {0} ELSE {1} END", 3L)]
    [Arguments("IF(TRUE, {0}, {1})", 1L)]
    [Arguments("IF(FALSE, {0}, {1})", 3L)]
    [Arguments("COALESCE({0}, {1})", 1L)]
    public async Task WidenNestedSharedPayload(string template, long expected)
    {
        const string narrow = "UNION_VALUE(payload := STRUCT_PACK(items := [1,2]))";
        const string wide = "UNION_VALUE(payload := STRUCT_PACK(items := [3::BIGINT]))";
        const string resultType = "UNION(payload STRUCT(items BIGINT[]))";
        var expression = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, narrow, wide);
        var sql = $"SELECT UNION_TAG(item) AS tag, UNION_EXTRACT(item, 'payload')['items'][1] AS v, typeof(item) AS kind FROM (SELECT {expression} AS item) t";
        var database = new Database();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["tag"]).IsEqualTo("payload");
        await Assert.That(row["v"]).IsEqualTo(expected);
        await Assert.That(row[Kind]).IsEqualTo(resultType);
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS item WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(resultType);
    }

    /// <summary>Never evaluates an invalid payload in an unselected tagged alternative.</summary>
    /// <param name="expression">Conditional containing an invalid unused payload.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN UNION_VALUE(i := 1) ELSE UNION_VALUE(s := CAST('bad' AS BIGINT)) END")]
    [Arguments("IF(TRUE, UNION_VALUE(i := 1), UNION_VALUE(s := CAST('bad' AS BIGINT)))")]
    [Arguments("COALESCE(UNION_VALUE(i := 1), UNION_VALUE(s := CAST('bad' AS BIGINT)))")]
    public async Task UnselectedPayloadIsLazy(string expression)
    {
        var sql = $"SELECT UNION_TAG(item) AS tag, UNION_EXTRACT(item, 'i') AS n FROM (SELECT {expression} AS item) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["tag"]).IsEqualTo("i");
        await Assert.That(row["n"]).IsEqualTo(1);
    }
}
