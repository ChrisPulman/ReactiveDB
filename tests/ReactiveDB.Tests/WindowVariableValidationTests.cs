// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of column-dependent window frame boundaries.</summary>
public sealed class WindowVariableValidationTests
{
    /// <summary>Rejects null, negative and nonnumeric offsets on either frame edge.</summary>
    /// <param name="unit">Window frame unit.</param>
    /// <param name="value">SQL value for the offset column.</param>
    /// <param name="frame">Frame boundaries referencing the offset column.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("ROWS", "NULL", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("ROWS", "-1", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("ROWS", "'bad'", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("GROUPS", "NULL", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("GROUPS", "-1", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("GROUPS", "'bad'", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("RANGE", "NULL", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("RANGE", "-1", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("RANGE", "'bad'", "BETWEEN delta PRECEDING AND CURRENT ROW")]
    [Arguments("ROWS", "NULL", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("ROWS", "-1", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("ROWS", "'bad'", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("GROUPS", "NULL", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("GROUPS", "-1", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("GROUPS", "'bad'", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("RANGE", "NULL", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("RANGE", "-1", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    [Arguments("RANGE", "'bad'", "BETWEEN CURRENT ROW AND delta FOLLOWING")]
    public async Task InvalidOffsetValuesThrow(string unit, string value, string frame)
    {
        var sql = $"SELECT SUM(id) OVER (ORDER BY id {unit} {frame}) AS total FROM (VALUES (1, {value})) t(id, delta)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Requires integral, representable offsets for physical and peer-group frames.</summary>
    /// <param name="unit">Window frame unit.</param>
    /// <param name="value">SQL value for the offset column.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("ROWS", "1.5")]
    [Arguments("GROUPS", "1.5")]
    [Arguments("ROWS", "2147483648")]
    public async Task InvalidIntegralOffsetsThrow(string unit, string value)
    {
        var sql = $"SELECT COUNT(*) OVER (ORDER BY id {unit} delta PRECEDING) AS total FROM (VALUES (1, {value})) t(id, delta)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Requires exactly one numeric ordering key for a numeric RANGE offset.</summary>
    /// <param name="ordering">Window ordering clause.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("")]
    [Arguments("ORDER BY id, delta")]
    [Arguments("ORDER BY label")]
    public async Task RangeRequiresOneNumericOrderKey(string ordering)
    {
        var sql = $"SELECT COUNT(*) OVER ({ordering} RANGE delta PRECEDING) AS total FROM (VALUES (1, 1, 'a')) t(id, delta, label)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>An unresolved frame reader reports the same binding error as other scalar expressions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnknownOffsetColumn()
    {
        const string sql = "SELECT SUM(id) OVER (ORDER BY id ROWS missing PRECEDING) AS total FROM (VALUES (1, 1)) t(id, delta)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Rejects invalid frame directions or boundary order.</summary>
    /// <param name="frame">Invalid frame clause.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("RANGE BETWEEN CURRENT ROW AND INTERVAL")]
    [Arguments("ROWS delta SIDEWAYS")]
    [Arguments("ROWS BETWEEN delta FOLLOWING AND delta PRECEDING")]
    [Arguments("GROUPS BETWEEN delta FOLLOWING AND CURRENT ROW")]
    [Arguments("RANGE BETWEEN CURRENT ROW AND delta PRECEDING")]
    public async Task InvalidBoundariesThrow(string frame)
    {
        var sql = $"SELECT SUM(id) OVER (ORDER BY id {frame}) AS total FROM (VALUES (1, 1)) t(id, delta)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
