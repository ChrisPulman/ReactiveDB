// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests ordinal binding, dependency safety and exact integer literals.</summary>
public sealed class SqliteGeneratedPlanTests
{
    /// <summary>Stored expressions cannot provide an implicit trailing default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingStoredField()
    {
        var table = SqliteTableInfo.Parse("CREATE TABLE t (n, result AS (n + 1) STORED)");
        var row = new SqliteLogicalRow(1, [1L]);
        await Assert.That(() => row.Read(table.Columns[1])).Throws<InvalidDataException>();
    }

    /// <summary>Unknown names and loops never reach record evaluation.</summary>
    /// <param name="columns">Generated field declarations.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a AS (a)")]
    [Arguments("a AS (b), b AS (a)")]
    [Arguments("a AS (missing)")]
    [Arguments("a AS (rowid)")]
    [Arguments("a AS (b), b AS (ifnull(1,a))")]
    public async Task InvalidDependency(string columns)
    {
        var table = SqliteTableInfo.Parse($"CREATE TABLE t (n, {columns})");
        await Assert.That(() => SqliteGeneratedPlan.Bind(table)).Throws<NotSupportedException>();
    }

    /// <summary>Handles a virtual dependency declared later and an opaque stored expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForwardReferences()
    {
        const string sql = "CREATE TABLE t (n, result AS (twice + stored), twice AS (N * 2), stored AS (foreign_function(n)) STORED)";
        var readers = SqliteGeneratedPlan.Bind(SqliteTableInfo.Parse(sql))!;
        const long raw = 3;
        const long stored = 5;
        var row = new SqliteLogicalRow(1, [raw, stored]);
        const long expected = 11;
        await Assert.That(readers[1](row)).IsEqualTo(expected);
    }

    /// <summary>Preserves the signed minimum without a floating intermediate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeLimit()
    {
        const string sql = "CREATE TABLE t (n, m BLOB AS (-9223372036854775808), r BLOB AS ((-9223372036854775808 + 1) % 2))";
        var readers = SqliteGeneratedPlan.Bind(SqliteTableInfo.Parse(sql))!;
        var row = new SqliteLogicalRow(1, [1L]);
        await Assert.That(readers[1](row)).IsEqualTo(long.MinValue);
        await Assert.That(readers[^1](row)).IsEqualTo(-1L);
    }

    /// <summary>Rejects excessive depth and repeated expansion in either declaration order.</summary>
    /// <param name="reverse">Whether dependents come first.</param>
    /// <param name="repeat">Whether each expression uses its dependency twice.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task BoundedDependencies(bool reverse, bool repeat)
    {
        const int count = 18;
        var columns = new string[count];
        for (var index = 0; index < count; index++)
        {
            var operand = $"v{index}";
            var expression = repeat ? $"{operand}+{operand}" : operand;
            columns[index] = $"v{index + 1} AS ({expression})";
        }

        if (reverse)
        {
            Array.Reverse(columns);
        }

        var table = SqliteTableInfo.Parse($"CREATE TABLE t (v0, {string.Join(", ", columns)})");
        await Assert.That(() => SqliteGeneratedPlan.Bind(table)).Throws<NotSupportedException>();
    }
}
