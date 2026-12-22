// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unsigned integer quotient and remainder across execution paths.</summary>
public sealed class BatchQuotientUnsignedTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Divisor for maximum values.</summary>
    private const ulong MaximumDivisor = 2;

    /// <summary>Remainder of each odd maximum divided by two.</summary>
    private const ulong MaximumRemainder = 1;

    /// <summary>Checks typed columns, maxima, zero operands and null propagation.</summary>
    /// <param name="type">Unsigned SQL column type.</param>
    /// <param name="maximum">Maximum value as a SQL literal.</param>
    /// <param name="maximumValue">Maximum value for expected arithmetic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UTINYINT", "255", 255UL)]
    [Arguments("USMALLINT", "65535", 65_535UL)]
    [Arguments("UINTEGER", "4294967295", 4_294_967_295UL)]
    public async Task UnsignedColumns_QuotientAndRemainder_MatchExecutionPaths(string type, string maximum, ulong maximumValue)
    {
        const string quotient = "quotient";
        const string remainder = "remainder";
        const int lastNull = 4;
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (a {type}, b {type})", CancellationToken.None);
        var insert = $"INSERT INTO t SELECT CASE WHEN i % 6 = 0 THEN {maximum} WHEN i % 6 = 1 THEN 0 WHEN i % 6 = 3 THEN NULL ELSE 7 END, "
            + "CASE WHEN i % 6 = 2 THEN 0 WHEN i % 6 = 4 THEN NULL WHEN i % 6 = 5 THEN 3 ELSE 2 END "
            + $"FROM range({RecordCount}) r(i)";
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);

        const string sql = "SELECT a // b AS quotient, a % b AS remainder FROM t";
        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, computed projection");
        await Assert.That(rendered.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        await Assert.That(Convert.ToUInt64(rows[0][quotient])).IsEqualTo(maximumValue / MaximumDivisor);
        await Assert.That(Convert.ToUInt64(rows[0][remainder])).IsEqualTo(MaximumRemainder);
        await Assert.That(Convert.ToUInt64(rows[1][quotient])).IsEqualTo(0UL);
        await Assert.That(Convert.ToUInt64(rows[1][remainder])).IsEqualTo(0UL);
        for (var index = 2; index <= lastNull; index++)
        {
            await Assert.That(rows[index][quotient]).IsNull();
            await Assert.That(rows[index][remainder]).IsNull();
        }
    }
}
