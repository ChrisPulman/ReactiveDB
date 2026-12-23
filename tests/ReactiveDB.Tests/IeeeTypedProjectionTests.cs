// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE unary signs and classifiers on mapped CLR floating-point rows.</summary>
public sealed class IeeeTypedProjectionTests
{
    /// <summary>Projects Single values without widening and preserves IEEE signs.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SingleProjectionPreservesBitsAndClassifiers()
    {
        float?[] values = [0F, -0F, float.Epsilon, -float.Epsilon, float.MaxValue, float.PositiveInfinity, float.NegativeInfinity, float.NaN, null];
        var columns = new Dictionary<string, Func<float?, object?>> { ["v"] = static value => value };
        var rows = await values.ToAsyncEnumerable().QuerySql(
            "SELECT -v AS negative, isnan(v) AS nan, isinf(v) AS infinite, isfinite(v) AS finite FROM inputs",
            columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            var row = rows[index];
            if (values[index] is not { } value)
            {
                foreach (var result in row.Values)
                {
                    await Assert.That(result).IsNull();
                }

                continue;
            }

            var negative = (float)row["negative"]!;
            if (float.IsNaN(value))
            {
                await Assert.That(float.IsNaN(negative)).IsTrue();
            }
            else
            {
                await Assert.That(BitConverter.SingleToInt32Bits(negative)).IsEqualTo(BitConverter.SingleToInt32Bits(-value));
            }

            await Assert.That(row["nan"]).IsEqualTo(float.IsNaN(value));
            await Assert.That(row["infinite"]).IsEqualTo(float.IsInfinity(value));
            await Assert.That(row["finite"]).IsEqualTo(float.IsFinite(value));
        }
    }

    /// <summary>Projects Double values with signed zeros, subnormals, infinities and NaNs.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DoubleProjectionPreservesBitsAndClassifiers()
    {
        double?[] values = [0D, -0D, double.Epsilon, -double.Epsilon, double.MaxValue, double.PositiveInfinity, double.NegativeInfinity, double.NaN, null];
        var columns = new Dictionary<string, Func<double?, object?>> { ["v"] = static value => value };
        var rows = await values.ToAsyncEnumerable().QuerySql(
            "SELECT -v AS negative, isnan(v) AS nan, isinf(v) AS infinite, isfinite(v) AS finite FROM inputs",
            columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            var row = rows[index];
            if (values[index] is not { } value)
            {
                foreach (var result in row.Values)
                {
                    await Assert.That(result).IsNull();
                }

                continue;
            }

            var negative = (double)row["negative"]!;
            if (double.IsNaN(value))
            {
                await Assert.That(double.IsNaN(negative)).IsTrue();
            }
            else
            {
                await Assert.That(BitConverter.DoubleToInt64Bits(negative)).IsEqualTo(BitConverter.DoubleToInt64Bits(-value));
            }

            await Assert.That(row["nan"]).IsEqualTo(double.IsNaN(value));
            await Assert.That(row["infinite"]).IsEqualTo(double.IsInfinity(value));
            await Assert.That(row["finite"]).IsEqualTo(double.IsFinite(value));
        }
    }
}
