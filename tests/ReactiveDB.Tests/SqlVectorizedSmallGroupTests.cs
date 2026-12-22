// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped keys and extrema for narrow integral storage types.</summary>
public sealed class SqlVectorizedSmallGroupTests
{
    /// <summary>Nullable keys and extrema retain their values and CLR types across vector batches.</summary>
    /// <param name="type">SQL storage type.</param>
    /// <param name="clrType">Expected CLR type name.</param>
    /// <param name="minimum">Minimum representable value.</param>
    /// <param name="maximum">Maximum representable value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "SByte", "-128", "127")]
    [Arguments("SMALLINT", "Int16", "-32768", "32767")]
    [Arguments("UTINYINT", "Byte", "0", "255")]
    [Arguments("USMALLINT", "UInt16", "0", "65535")]
    [Arguments("UINTEGER", "UInt32", "0", "4294967295")]
    public async Task GroupedKeysAndExtremaAcrossBatches(string type, string clrType, string minimum, string maximum)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (k {type}, v {type})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN NULL ELSE i % 3 END, "
            + "CASE WHEN i % 2 = 0 THEN NULL ELSE 1 END FROM range(5000) r(i)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t VALUES (1, 1), (3, {minimum}), (3, {maximum}), (3, NULL), "
            + $"(4, NULL), ({minimum}, NULL), ({maximum}, NULL)", CancellationToken.None);

        const string sql = "SELECT k, COUNT(*) AS n, COUNT(v) AS c, MIN(v) AS lo, MAX(v) AS hi FROM t GROUP BY k";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        var rows = result.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        const int GroupCount = 7;
        await Assert.That(rows.Length).IsEqualTo(GroupCount);
        await Assert.That(result).Contains($"k={clrType}:3;n=Int64:3;c=Int64:2;lo={clrType}:{minimum};hi={clrType}:{maximum};");
        await Assert.That(result).Contains($"k={clrType}:4;n=Int64:1;c=Int64:0;lo=:;hi=:;");
        await Assert.That(result).Contains($"k={clrType}:{minimum};n=Int64:1;c=Int64:0;lo=:;hi=:;");
        await Assert.That(result).Contains($"k={clrType}:{maximum};n=Int64:1;c=Int64:0;lo=:;hi=:;");
        await Assert.That(result).Contains($"k={clrType}:1;n=Int64:1668;");
        await Assert.That(result).Contains("k=:;n=Int64:1667;");

        var extrema = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT MIN(v) AS lo, MAX(v) AS hi FROM t", SqlVectorizedFixture.Aggregate);
        await Assert.That(extrema).IsEqualTo($"lo={clrType}:{minimum};hi={clrType}:{maximum};\n");
    }
}
