// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies hyperbolic SQL functions.</summary>
public sealed class HyperbolicTests
{
    /// <summary>Checks identities, conversions and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Values()
    {
        const double pair = 2;
        const double negativePair = -2;
        const double fraction = 0.5;
        await GroupingAssertions.CheckAsync(
            "SELECT sinh(0),cosh(0),tanh(0),asinh(0),acosh(1),atanh(0),atanh(1),atanh(-1),isnan(acosh(0))",
            [[0D, 1D, 0D, 0D, 0D, 0D, double.PositiveInfinity, double.NegativeInfinity, true]]);
        await GroupingAssertions.CheckAsync(
            "SELECT sinh(NULL),cosh(NULL),tanh(NULL),asinh(NULL),acosh(NULL),atanh(NULL),sinh(1),cosh(-1),tanh(-1),asinh(-2),acosh(2),atanh(0.5)",
            [[null, null, null, null, null, null, Math.Sinh(1), Math.Cosh(-1), Math.Tanh(-1), Math.Asinh(negativePair), Math.Acosh(pair), Math.Atanh(fraction)]]);
    }

    /// <summary>Rejects invalid domains and signatures.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        string[] queries =
        [
            "SELECT atanh(2)", "SELECT atanh(-2)", "SELECT sinh('x')", "SELECT cosh('x')", "SELECT tanh('x')",
            "SELECT asinh('x')", "SELECT acosh('x')", "SELECT atanh('x')", "SELECT sinh()", "SELECT cosh(1,2)",
        ];
        foreach (var sql in queries)
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
