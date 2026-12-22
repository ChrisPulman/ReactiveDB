// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floor quotient and divisor-signed remainder across numeric types.</summary>
public sealed class NumericFloorDivisionTests
{
    /// <summary>Negative floored quotient for seven divided by negative two.</summary>
    private const double NegativeFloor = -4D;

    /// <summary>Positive floored quotient for two negative operands.</summary>
    private const double PositiveFloor = 3D;

    /// <summary>Negative floored quotient in single precision.</summary>
    private const float NegativeFloorFloat = -4F;

    /// <summary>Extended integer and mixed signed operands use floating results with divisor-signed remainders.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtendedAndSignedOperands()
    {
        const int unsignedWidth = 128;
        const string sql = "SELECT fdiv(CAST('-7' AS BIGNUM), 2) AS bq, fmod(CAST('-7' AS BIGNUM), 2) AS br, "
            + "fdiv(CAST(7 AS UHUGEINT), -2) AS uq, fmod(CAST(7 AS UHUGEINT), -2) AS ur, "
            + "fdiv(-7, CAST(-2 AS BIGNUM)) AS nq, fmod(-7, CAST(-2 AS BIGNUM)) AS nr, "
            + "fdiv(CAST('340282366920938463463374607431768211455' AS UHUGEINT), 1) AS wide_q, "
            + "fmod(CAST('340282366920938463463374607431768211455' AS UHUGEINT), 1) AS wide_r";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["bq"]).IsEqualTo(NegativeFloor);
        await Assert.That(row["br"]).IsEqualTo(1D);
        await Assert.That(row["uq"]).IsEqualTo(NegativeFloor);
        await Assert.That(row["ur"]).IsEqualTo(-1D);
        await Assert.That(row["nq"]).IsEqualTo(PositiveFloor);
        await Assert.That(row["nr"]).IsEqualTo(-1D);
        await Assert.That(row["wide_q"]).IsEqualTo(Math.ScaleB(1D, unsignedWidth));
        await Assert.That(row["wide_r"]).IsEqualTo(0D);
        await Assert.That(row["bq"]).IsTypeOf<double>();
        await Assert.That(row["ur"]).IsTypeOf<double>();
    }

    /// <summary>FLOAT selects single precision unless a DOUBLE operand is present.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FloatInputsSelectSinglePrecision()
    {
        const string sql = "SELECT fdiv(CAST(-7 AS FLOAT), CAST(2 AS FLOAT)) AS both_q, "
            + "fmod(CAST(-7 AS FLOAT), CAST(2 AS FLOAT)) AS both_r, "
            + "fdiv(CAST(-7 AS FLOAT), 2) AS mixed_q, fmod(7, CAST(-2 AS FLOAT)) AS mixed_r, "
            + "fdiv(CAST(-7 AS BIGNUM), CAST(2 AS FLOAT)) AS big_q, "
            + "fmod(CAST(7 AS FLOAT), CAST(-2 AS BIGNUM)) AS big_r, "
            + "fdiv(CAST(-7 AS FLOAT), CAST(2 AS DOUBLE)) AS double_q, "
            + "fmod(CAST(7 AS DOUBLE), CAST(-2 AS FLOAT)) AS double_r";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var name in new[] { "both_q", "mixed_q", "big_q" })
        {
            await Assert.That(row[name]).IsTypeOf<float>();
            await Assert.That(row[name]).IsEqualTo(NegativeFloorFloat);
        }

        await Assert.That(row["both_r"]).IsTypeOf<float>();
        await Assert.That(row["both_r"]).IsEqualTo(1F);
        foreach (var name in new[] { "mixed_r", "big_r" })
        {
            await Assert.That(row[name]).IsTypeOf<float>();
            await Assert.That(row[name]).IsEqualTo(-1F);
        }

        await Assert.That(row["double_q"]).IsTypeOf<double>();
        await Assert.That(row["double_q"]).IsEqualTo(NegativeFloor);
        await Assert.That(row["double_r"]).IsTypeOf<double>();
        await Assert.That(row["double_r"]).IsEqualTo(-1D);
    }

    /// <summary>Null in either argument produces null for both functions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullOperandsPropagate()
    {
        const string sql = "SELECT fdiv(NULL, CAST(2 AS UHUGEINT)) AS a, fdiv(CAST(7 AS BIGNUM), NULL) AS b, "
            + "fmod(NULL, CAST(2 AS FLOAT)) AS c, fmod(CAST(7 AS FLOAT), NULL) AS d";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var name in new[] { "a", "b", "c", "d" })
        {
            await Assert.That(row[name]).IsNull();
        }
    }

    /// <summary>Retains runtime precision selection if either input lacks metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicOperands()
    {
        Func<int, object?> dynamicValue = static value => value;
        var typed = SqlDeclaredReader<int>.Bind(static _ => 1F, "FLOAT");
        var left = SqlQuotient.Bind("FDIV", [dynamicValue, typed])!;
        var right = SqlQuotient.Bind("FMOD", [typed, dynamicValue])!;
        await Assert.That(SqlTypeInspection.Declaration(left)).IsNull();
        await Assert.That(SqlTypeInspection.Declaration(right)).IsNull();
        await Assert.That(left(1)).IsEqualTo(1F);
        await Assert.That(right(1)).IsEqualTo(0F);
    }
}
