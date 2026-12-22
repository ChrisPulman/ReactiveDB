// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested set comparison, multiplicity, and conversion diagnostics.</summary>
public sealed class QuerySetTests
{
    /// <summary>Nested operands contain equal null-bearing lists with different numeric types.</summary>
    private const string Left = "SELECT CAST([[1,NULL],[]] AS INTEGER[][]) AS v FROM range(3)";

    /// <summary>Right operand has fewer equal nested values.</summary>
    private const string Right = "SELECT CAST([[1,NULL],[]] AS BIGINT[][]) AS v FROM range(2)";

    /// <summary>Counts recursively equal nested values using bag semantics.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="expected">Expected multiplicity.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("UNION ALL", 5)]
    [Arguments("INTERSECT", 1)]
    [Arguments("INTERSECT ALL", 2)]
    [Arguments("EXCEPT", 0)]
    [Arguments("EXCEPT ALL", 1)]
    public async Task NestedMultiplicity(string operation, int expected)
    {
        var db = new Database();
        var rows = await db.Current.QuerySql($"{Left} {operation} {Right}", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        foreach (var row in rows)
        {
            var nested = (System.Collections.IList)row["v"]!;
            var first = (System.Collections.IList)nested[0]!;
            await Assert.That(first[0]).IsEqualTo((object)1L);
            await Assert.That(first[1]).IsNull();
            await Assert.That(((System.Collections.IList)nested[1]!).Count).IsEqualTo(0);
        }
    }

    /// <summary>Does not hide nested operand conversion failures during set execution.</summary>
    /// <param name="operation">Set operation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("UNION ALL")]
    [Arguments("UNION")]
    [Arguments("INTERSECT ALL")]
    [Arguments("EXCEPT ALL")]
    public async Task InvalidNestedOperandReportsPath(string operation)
    {
        var sql = $"SELECT CAST([['1'],['bad']] AS INTEGER[][]) AS v {operation} SELECT CAST([[1],[2]] AS INTEGER[][]) AS v";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessage("Cannot convert list element at $[2][1].");
    }
}
