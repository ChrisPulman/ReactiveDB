// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Table histogram SQL contracts.</summary>
public sealed class HistogramTableTests
{
    /// <summary>First boundary.</summary>
    private const long First = 2;

    /// <summary>Final boundary.</summary>
    private const long Last = 4;

    /// <summary>Interval count.</summary>
    private const ulong Pair = 2;

    /// <summary>Total observations.</summary>
    private const ulong Total = 4;

    /// <summary>Counts equal width intervals through a scoped relation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Width()
    {
        await GroupingAssertions.CheckAsync("WITH t AS (SELECT i FROM range(1,5) r(i)) SELECT * FROM histogram_values(t,i,2,'equi-width')", [[First, Pair], [Last, Pair]]);
        await GroupingAssertions.CheckAsync("WITH t AS (SELECT 'x' AS i) SELECT * FROM histogram(t,i)", [["x", 1UL, "█"]]);
        await GroupingAssertions.CheckAsync("WITH t AS (SELECT i FROM (VALUES (4),(1),(2),(3)) v(i)) SELECT * FROM histogram_values(t,i,2,'equi-width')", [[First, Pair], [Last, Pair]]);
        await GroupingAssertions.CheckAsync("WITH t AS (SELECT NULL AS i) SELECT * FROM histogram_values(t,i)", []);
    }

    /// <summary>Exercises all boundary selection techniques.</summary>
    /// <param name="technique">Technique.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("auto")]
    [Arguments("sample")]
    [Arguments("equi-height")]
    [Arguments("equi-width-nice")]
    public async Task Techniques(string technique)
    {
        var rows = await new Database().Current.QuerySql($"WITH t AS (SELECT i FROM range(1,5) r(i)) SELECT * FROM histogram_values(t,i,2,'{technique}')", CancellationToken.None).ToArrayAsync();
        ulong total = 0;
        foreach (var row in rows)
        {
            total += (ulong)row["count"]!;
        }

        await Assert.That(total).IsEqualTo(Total);
    }

    /// <summary>Checks identifier spelling and partial consumption.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ScopedNames()
    {
        await Assert.That(SqlHistogramTable.Applies(SqlGrammar.Parse("SELECT * FROM t"))).IsFalse();
        await GroupingAssertions.CheckAsync("WITH table_name AS (SELECT i FROM range(1,5) r(i)) SELECT * FROM histogram_values('table_name','i',2,'equi-width') LIMIT 1", [[First, Pair]]);
    }

    /// <summary>Rejects malformed calls.</summary>
    /// <param name="arguments">Invalid arguments.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("t")]
    [Arguments("t,i,2,auto")]
    [Arguments("t,i,2,'auto")]
    [Arguments("t,i,2,auto'")]
    [Arguments("'t,i")]
    [Arguments("t',i")]
    [Arguments("'''t''',i")]
    [Arguments("t,i,2,'auto',3")]
    [Arguments("t,i,1000001")]
    [Arguments("'',i")]
    [Arguments("'a-b',i")]
    [Arguments("NULL,i")]
    [Arguments("t,NULL")]
    [Arguments("t,i,0")]
    [Arguments("t,i,NULL")]
    [Arguments("t,i,2,'unknown'")]
    public async Task Invalid(string arguments) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT * FROM histogram_values({arguments})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
