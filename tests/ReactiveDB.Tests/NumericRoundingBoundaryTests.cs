// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks extended integer rounding at coarse decimal positions.</summary>
public sealed class NumericRoundingBoundaryTests
{
    /// <summary>Unsigned decimal rounding position.</summary>
    private const int UnsignedPlaces = 38;

    /// <summary>Arbitrary-precision decimal rounding position.</summary>
    private const int BigPlaces = 50;

    /// <summary>Base for decimal powers.</summary>
    private const int DecimalBase = 10;

    /// <summary>Rounds unsigned values at the highest decimal position with representable midpoints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedCoarseMidpoints()
    {
        var half = $"5{new string('0', UnsignedPlaces - 1)}";
        var odd = $"15{new string('0', UnsignedPlaces - 1)}";
        var unit = UInt128.Parse($"1{new string('0', UnsignedPlaces)}", CultureInfo.InvariantCulture);
        var sql = $"SELECT round('{half}'::UHUGEINT,-38) AS away, roundbankers('{half}'::UHUGEINT,-38) AS even, "
            + $"roundbankers('{odd}'::UHUGEINT,-38) AS odd, typeof(roundbankers('{half}'::UHUGEINT,-38)) AS kind";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["away"]).IsEqualTo(unit);
        await Assert.That(row["even"]).IsEqualTo(UInt128.Zero);
        await Assert.That(row["odd"]).IsEqualTo(unit + unit);
        await Assert.That(row["kind"]).IsEqualTo("UHUGEINT");
    }

    /// <summary>Checks signed arbitrary-width ties at a much coarser position than tens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BigIntegerCoarseMidpoints()
    {
        var half = $"5{new string('0', BigPlaces - 1)}";
        var odd = $"15{new string('0', BigPlaces - 1)}";
        var unit = BigInteger.Pow(DecimalBase, BigPlaces);
        var sql = $"SELECT round('{half}'::BIGNUM,-50) AS positive, round('-{half}'::BIGNUM,-50) AS negative, "
            + $"roundbankers('{half}'::BIGNUM,-50) AS even, roundbankers('-{odd}'::BIGNUM,-50) AS odd, "
            + $"typeof(roundbankers('{half}'::BIGNUM,-50)) AS kind";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["positive"]).IsEqualTo(unit);
        await Assert.That(row["negative"]).IsEqualTo(-unit);
        await Assert.That(row["even"]).IsEqualTo(BigInteger.Zero);
        await Assert.That(row["odd"]).IsEqualTo(-(unit + unit));
        await Assert.That(row["kind"]).IsEqualTo("BIGNUM");
    }

    /// <summary>Returns a correctly typed zero for the minimum precision in both round variants.</summary>
    /// <param name="function">Rounding function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("round")]
    [Arguments("roundbankers")]
    public async Task MinimumPrecisionRetainsTypes(string function)
    {
        var sql = $"SELECT {function}('340282366920938463463374607431768211455'::UHUGEINT,-2147483648) AS u, "
            + $"{function}('-12345678901234567890123456789012345678901'::BIGNUM,-2147483648) AS b, "
            + $"typeof({function}('1'::UHUGEINT,-2147483648)) AS ut, typeof({function}('1'::BIGNUM,-2147483648)) AS bt";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["u"]).IsEqualTo(UInt128.Zero);
        await Assert.That(row["b"]).IsEqualTo(BigInteger.Zero);
        await Assert.That(row["ut"]).IsEqualTo("UHUGEINT");
        await Assert.That(row["bt"]).IsEqualTo("BIGNUM");
    }
}
