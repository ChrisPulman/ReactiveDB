// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks packed bit SQL comparison and key semantics.</summary>
public sealed class SqlBitComparisonTests
{
    /// <summary>Orders prefixes and retains distinct logical lengths.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderingDistinctAndGrouping()
    {
        const string source = "(VALUES (CAST('1' AS BIT)), (CAST('10' AS BIT)), (CAST('0' AS BIT)), (CAST('00' AS BIT)), (CAST('1' AS BIT))) t(b)";
        var rows = await new Database().Current.QuerySql($"SELECT DISTINCT b FROM {source} ORDER BY b", CancellationToken.None).ToArrayAsync();
        string[] expected = ["0", "00", "1", "10"];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["b"]).IsEqualTo(BitString.Parse(expected[index]));
        }

        var groups = await new Database().Current.QuerySql($"SELECT b, COUNT(*) AS n FROM {source} GROUP BY b ORDER BY b", CancellationToken.None).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(expected.Length);
        const long duplicateCount = 2;
        const int duplicateIndex = 2;
        await Assert.That(groups[duplicateIndex]["n"]).IsEqualTo(duplicateCount);
    }

    /// <summary>Uses logical bits for equality and length-sensitive prefixes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EqualityUsesLogicalLength()
    {
        const string sql = "SELECT CAST('1' AS BIT) = CAST('1' AS BIT) AS same, CAST('1' AS BIT) = CAST('10' AS BIT) AS different";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That((bool)rows[0]["same"]!).IsTrue();
        await Assert.That((bool)rows[0]["different"]!).IsFalse();
    }

    /// <summary>Rejects implicit comparisons with other scalar domains.</summary>
    /// <param name="operand">Incompatible SQL operand.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("1")]
    [Arguments("'1'")]
    [Arguments("TRUE")]
    public async Task IncompatibleComparisonThrows(string operand)
    {
        var sql = $"SELECT CAST('1' AS BIT) < {operand}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
    }
}
