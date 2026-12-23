// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks map-valued conditional promotion and lazy branch evaluation.</summary>
public sealed class StructuralMapConditionalTests
{
    /// <summary>Common promoted map type.</summary>
    private const string MapType = "MAP(BIGINT, DOUBLE)";

    /// <summary>Lower-width map branch.</summary>
    private const string Narrow = "CAST(MAP([1], [2]) AS MAP(INTEGER, INTEGER))";

    /// <summary>Higher-width map branch.</summary>
    private const string Wide = "CAST(MAP([3], [4]) AS MAP(BIGINT, DOUBLE))";

    /// <summary>Column containing the result declaration.</summary>
    private const string KindColumn = "kind";

    /// <summary>Type column returned by DESCRIBE.</summary>
    private const string SchemaTypeColumn = "column_type";

    /// <summary>Nested fields in narrow-branch order.</summary>
    private const string NarrowFirstType = "MAP(BIGINT, STRUCT(a BIGINT, b VARCHAR))";

    /// <summary>Nested fields in wide-branch order.</summary>
    private const string WideFirstType = "MAP(BIGINT, STRUCT(b VARCHAR, a BIGINT))";

    /// <summary>Promotes keys and values in either selected branch and declares the same result on empty input.</summary>
    /// <param name="template">Conditional SQL with placeholders for the two map expressions.</param>
    /// <param name="key">Expected promoted key.</param>
    /// <param name="value">Expected promoted value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN {0} ELSE {1} END", 1L, 2D)]
    [Arguments("CASE WHEN FALSE THEN {0} ELSE {1} END", 3L, 4D)]
    [Arguments("CASE 1 WHEN 1 THEN {0} ELSE {1} END", 1L, 2D)]
    [Arguments("CASE 1 WHEN 0 THEN {0} ELSE {1} END", 3L, 4D)]
    [Arguments("IF(TRUE, {0}, {1})", 1L, 2D)]
    [Arguments("IF(FALSE, {0}, {1})", 3L, 4D)]
    public async Task BranchesPromoteMap(string template, long key, double value)
    {
        var expression = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, Narrow, Wide);
        var database = new Database();
        var sql = $"SELECT map_keys(item)[1] AS k, map_extract_value(item, CAST({key} AS BIGINT)) AS v, typeof(item) AS kind FROM (SELECT {expression} AS item) t";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["k"]).IsEqualTo(key);
        await Assert.That(row["v"]).IsEqualTo(value);
        await Assert.That(row[KindColumn]).IsEqualTo(MapType);
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS item WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema[SchemaTypeColumn]).IsEqualTo(MapType);
    }

    /// <summary>Returns a null map while retaining the common declared type.</summary>
    /// <param name="expression">Conditional map expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("IF(TRUE, NULL::MAP(INTEGER, INTEGER), NULL::MAP(BIGINT, DOUBLE))")]
    [Arguments("CASE WHEN TRUE THEN NULL::MAP(INTEGER, INTEGER) ELSE NULL::MAP(BIGINT, DOUBLE) END")]
    public async Task TypedNulls(string expression)
    {
        var database = new Database();
        var row = await database.Current.QuerySql($"SELECT {expression} AS item, typeof({expression}) AS kind", CancellationToken.None).SingleAsync();
        await Assert.That(row["item"]).IsNull();
        await Assert.That(row[KindColumn]).IsEqualTo(MapType);
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS item WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema[SchemaTypeColumn]).IsEqualTo(MapType);
    }

    /// <summary>Aligns nested struct fields by name when a map-valued branch is selected.</summary>
    /// <param name="template">Conditional expression template.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN {0} ELSE {1} END")]
    [Arguments("IF(TRUE, {0}, {1})")]
    public async Task NestedStructFields(string template)
    {
        const string left = "CAST(MAP([1], [STRUCT_PACK(a := 2)]) AS MAP(INTEGER, STRUCT(a INTEGER)))";
        const string right = "CAST(MAP([3], [STRUCT_PACK(b := 'x', a := 4)]) AS MAP(BIGINT, STRUCT(b VARCHAR, a BIGINT)))";
        const string expectedType = "MAP(BIGINT, STRUCT(a BIGINT, b VARCHAR))";
        var expression = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, left, right);
        var sql = "SELECT struct_extract(map_extract_value(item, 1::BIGINT), 'a') AS a, "
            + $"struct_extract(map_extract_value(item, 1::BIGINT), 'b') AS b, typeof(item) AS kind FROM (SELECT {expression} AS item) t";
        var database = new Database();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const long expected = 2;
        await Assert.That(row["a"]).IsEqualTo(expected);
        await Assert.That(row["b"]).IsNull();
        await Assert.That(row[KindColumn]).IsEqualTo(expectedType);
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS item WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema[SchemaTypeColumn]).IsEqualTo(expectedType);
    }

    /// <summary>Preserves field order and fills missing fields for reversed branches and COALESCE.</summary>
    /// <param name="template">Conditional expression template.</param>
    /// <param name="key">Selected map key.</param>
    /// <param name="number">Expected widened field value.</param>
    /// <param name="text">Expected optional field value.</param>
    /// <param name="expectedType">Common map declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CASE WHEN FALSE THEN {1} ELSE {0} END", 1L, 2L, null, WideFirstType)]
    [Arguments("IF(FALSE, {1}, {0})", 1L, 2L, null, WideFirstType)]
    [Arguments("CASE WHEN TRUE THEN {1} ELSE {0} END", 3L, 4L, "x", WideFirstType)]
    [Arguments("IF(TRUE, {1}, {0})", 3L, 4L, "x", WideFirstType)]
    [Arguments("COALESCE(NULL::MAP(BIGINT, STRUCT(b VARCHAR, a BIGINT)), {0})", 1L, 2L, null, WideFirstType)]
    [Arguments("COALESCE({0}, NULL::MAP(BIGINT, STRUCT(b VARCHAR, a BIGINT)))", 1L, 2L, null, NarrowFirstType)]
    [Arguments("COALESCE(NULL::MAP(INTEGER, STRUCT(a INTEGER)), {1})", 3L, 4L, "x", NarrowFirstType)]
    public async Task ReversedAndCoalescedNestedMaps(string template, long key, long number, string? text, string expectedType)
    {
        const string left = "CAST(MAP([1], [STRUCT_PACK(a := 2)]) AS MAP(INTEGER, STRUCT(a INTEGER)))";
        const string right = "CAST(MAP([3], [STRUCT_PACK(b := 'x', a := 4)]) AS MAP(BIGINT, STRUCT(b VARCHAR, a BIGINT)))";
        var expression = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, left, right);
        var sql = $"SELECT struct_extract(map_extract_value(item, CAST({key} AS BIGINT)), 'a') AS a, "
            + $"struct_extract(map_extract_value(item, CAST({key} AS BIGINT)), 'b') AS b, typeof(item) AS kind FROM (SELECT {expression} AS item) t";
        var database = new Database();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(number);
        await Assert.That(row["b"]).IsEqualTo(text);
        await Assert.That(row[KindColumn]).IsEqualTo(expectedType);
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS item WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema[SchemaTypeColumn]).IsEqualTo(expectedType);
    }

    /// <summary>Does not evaluate an invalid value in the unselected map branch.</summary>
    /// <param name="template">Conditional expression template.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN {0} ELSE {1} END")]
    [Arguments("IF(FALSE, {1}, {0})")]
    public async Task UnselectedInvalidMapIsLazy(string template)
    {
        const string invalid = "CAST(MAP([3], [CAST('bad' AS DOUBLE)]) AS MAP(BIGINT, DOUBLE))";
        var expression = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, Narrow, invalid);
        var sql = $"SELECT map_extract_value({expression}, 1::BIGINT) AS v, typeof({expression}) AS kind";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const double expected = 2;
        await Assert.That(row["v"]).IsEqualTo(expected);
        await Assert.That(row[KindColumn]).IsEqualTo(MapType);
    }
}
