// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Dependent document traversal resets for each input row.</summary>
public sealed class JsonLateralTests
{
    /// <summary>Second input row identifier.</summary>
    private const int SecondRow = 2;

    /// <summary>Third input row identifier.</summary>
    private const int ThirdRow = 3;

    /// <summary>First object member identifier.</summary>
    private const ulong MemberId = 2;

    /// <summary>Checks implicit and explicit correlation with independent documents.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Documents()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT e.n,j.value FROM (VALUES (1,'[10]'),(2,'[20]')) e(n,doc), json_each(e.doc) j ORDER BY e.n",
            [[1, "10"], [SecondRow, "20"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT e.n,j.value FROM (VALUES (1,'[10]'),(2,'[]'),(3,NULL)) e(n,doc) LEFT JOIN LATERAL json_each(e.doc) j ON true ORDER BY e.n",
            [[1, "10"], [SecondRow, null], [ThirdRow, null]]);
    }

    /// <summary>Checks bound paths, missing members, invalid values and cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PathsAndErrors()
    {
        await GroupingAssertions.CheckAsync(
            """SELECT e.n,j.value,j.id FROM (VALUES (1,'{"a":1}','$.a'),(2,'{"a":2}','$.a')) e(n,doc,p) CROSS JOIN json_tree(e.doc,e.p) j ORDER BY e.n""",
            [[1, "1", MemberId], [SecondRow, "2", MemberId]]);
        await GroupingAssertions.CheckAsync(
            "SELECT j.value FROM (VALUES ('{}'),('[]'),(NULL)) e(doc), LATERAL json_each(e.doc,'$.absent') j",
            []);
        await GroupingAssertions.CheckAsync(
            "SELECT j.value FROM (VALUES ('[1]')) e(doc) JOIN json_each(coalesce(e.doc,'[]')) j ON true",
            [["1"]]);
        foreach (var sql in new[]
        {
            "SELECT * FROM (VALUES ('bad')) e(doc), json_each(e.doc) j",
            "SELECT * FROM (VALUES (1)) e(doc), json_each(e.doc) j",
            "SELECT * FROM (VALUES ('[1]')) e(doc), json_each(e.doc,1) j",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }

        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT j.rowid FROM (VALUES (1,'[1]')) e(rowid,doc), json_each(e.doc) j",
            CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(async () => await new Database().Current.QuerySql(
            "SELECT * FROM (VALUES ('[1]')) e(doc), json_each(e.doc) j",
            cancelled.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }
}
