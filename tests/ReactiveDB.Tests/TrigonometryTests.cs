// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies trigonometric SQL functions.</summary>
public sealed class TrigonometryTests
{
    /// <summary>Checks identities, conversions and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Values()
    {
        const double quarter = 4;
        const double halfTurn = 180;
        await GroupingAssertions.CheckAsync(
            "SELECT sin(0),cos(0),tan(0),cot(pi()/4),atan(0),atan2(0,1),asin(0),acos(1),degrees(0),radians(0)",
            [[0D, 1D, 0D, 1D / Math.Tan(Math.PI / quarter), 0D, 0D, 0D, 0D, 0D, 0D]]);
        await GroupingAssertions.CheckAsync("SELECT sin(NULL),atan2(NULL,1),atan2(1,NULL),pi(),degrees(pi()),radians(180)", [[null, null, null, Math.PI, halfTurn, Math.PI]]);
    }

    /// <summary>Rejects invalid domains and signatures.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        foreach (var sql in new[] { "SELECT asin(2)", "SELECT asin(-2)", "SELECT acos(2)", "SELECT acos(-2)", "SELECT sin('x')", "SELECT sin()", "SELECT pi(1)", "SELECT atan2(1)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
