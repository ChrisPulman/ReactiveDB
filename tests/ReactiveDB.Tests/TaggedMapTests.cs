// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conditional map promotion with differently tagged union values.</summary>
public sealed class TaggedMapTests
{
    /// <summary>Tag projection column.</summary>
    private const string TagColumn = "tag";

    /// <summary>Numeric tagged value.</summary>
    private const int Number = 7;

    /// <summary>Numeric branch map declaration.</summary>
    private const string NumericMap = "CAST(MAP([1],[UNION_VALUE(number := 7)]) AS MAP(INTEGER,UNION(number INTEGER)))";

    /// <summary>Text branch map declaration with wider keys.</summary>
    private const string TextMap = "CAST(MAP([1],[UNION_VALUE(text := 'hello')]) AS MAP(BIGINT,UNION(text VARCHAR)))";

    /// <summary>Conditional expressions retain both union tags while widening map keys.</summary>
    /// <param name="expression">Conditional map expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"CASE WHEN flag THEN {NumericMap} ELSE {TextMap} END")]
    [Arguments($"IF(flag,{NumericMap},{TextMap})")]
    public async Task ConditionalMapsPreserveTags(string expression)
    {
        var sql = "SELECT flag,map_keys(m)[1] AS map_key,union_tag(m[1]) AS tag,"
            + "union_extract(m[1],'number') AS n,union_extract(m[1],'text') AS t "
            + $"FROM (SELECT flag,{expression} AS m FROM (VALUES (TRUE),(FALSE)) source(flag)) q ORDER BY flag DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int rowCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        foreach (var row in rows)
        {
            await Assert.That(row["map_key"]).IsEqualTo(1L);
        }

        await Assert.That(rows[0][TagColumn]).IsEqualTo("number");
        await Assert.That(rows[0]["n"]).IsEqualTo(Number);
        await Assert.That(rows[0]["t"]).IsNull();
        await Assert.That(rows[1][TagColumn]).IsEqualTo("text");
        await Assert.That(rows[1]["n"]).IsNull();
        await Assert.That(rows[1]["t"]).IsEqualTo("hello");
    }

    /// <summary>A null active member remains tagged after conditional map promotion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullMemberKeepsItsTag()
    {
        const string nullMap = "CAST(MAP([1],[UNION_VALUE(number := NULL)]) AS MAP(INTEGER,UNION(number INTEGER)))";
        const string sql = "SELECT map_keys(m)[1] AS k,union_tag(m[1]) AS tag,union_extract(m[1],'number') AS value "
            + $"FROM (SELECT CASE WHEN flag THEN {nullMap} ELSE {TextMap} END AS m FROM (VALUES (TRUE)) s(flag)) q";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["k"]).IsEqualTo(1L);
        await Assert.That(row[TagColumn]).IsEqualTo("number");
        await Assert.That(row["value"]).IsNull();
    }
}
