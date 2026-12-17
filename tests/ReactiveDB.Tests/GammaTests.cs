// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Gamma function contracts.</summary>
public sealed class GammaTests
{
    /// <summary>Checks factorial values, reflection, overflow and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Values()
    {
        const double factorial = 24;
        const double reflected = -3.544908;
        const double largeLog = 857.9337;
        await GroupingAssertions.CheckAsync(
            "SELECT gamma(5), round(lgamma(2)), gamma(NULL), lgamma(NULL), isinf(gamma(200)), isnan(gamma(-1)), "
            + "isinf(lgamma(0)), isinf(gamma(0)), round(gamma(-0.5), 6), round(lgamma(200), 4)",
            [[factorial, 0D, null, null, true, true, true, true, reflected, largeLog]]);
        await GroupingAssertions.CheckAsync(
            "SELECT isnan(gamma('-Infinity'::DOUBLE)), isinf(gamma('Infinity'::DOUBLE)), isnan(lgamma('NaN'::DOUBLE)), "
            + "isinf(lgamma('-Infinity'::DOUBLE)), gamma(1), isfinite(gamma(0.5)), isinf(lgamma(-2)), lgamma(1)",
            [[true, true, true, true, 1D, true, true, 0D]]);
    }

    /// <summary>Rejects invalid arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT gamma()", "SELECT lgamma(1,2)", "SELECT gamma('x')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
