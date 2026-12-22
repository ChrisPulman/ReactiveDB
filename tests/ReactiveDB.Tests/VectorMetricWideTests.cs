// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks vector metrics with wide integer and decimal components.</summary>
public sealed class VectorMetricWideTests
{
    /// <summary>Signed wide integer declaration.</summary>
    private const string HugeInt = "HUGEINT";

    /// <summary>Unsigned wide integer declaration.</summary>
    private const string UnsignedHugeInt = "UHUGEINT";

    /// <summary>Arbitrary precision integer declaration.</summary>
    private const string BigNum = "BIGNUM";

    /// <summary>Wide decimal declaration.</summary>
    private const string WideDecimal = "DECIMAL(38,2)";

    /// <summary>Expected length of a three-dimensional cross product.</summary>
    private const int Dimensions = 3;

    /// <summary>Last component of a three-dimensional vector.</summary>
    private const int Last = 2;

    /// <summary>Expected distance of a three-four vector from zero.</summary>
    private const double Distance = 5D;

    /// <summary>Expected dot product of the three-four vector with itself.</summary>
    private const double Square = 25D;

    /// <summary>Expected cosine with the first unit vector.</summary>
    private const double Cosine = 0.6D;

    /// <summary>List and array metrics accept wide components on either or both sides.</summary>
    /// <param name="type">Wide SQL element declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HugeInt)]
    [Arguments(UnsignedHugeInt)]
    [Arguments(BigNum)]
    [Arguments(WideDecimal)]
    public async Task MetricsAcceptWideElementsOnEitherSide(string type)
    {
        var wide = $"CAST([3,4] AS {type}[])";
        var zero = $"CAST([0,0] AS {type}[])";
        var sql = $"SELECT list_distance({wide}, [0,0]) AS left_d, array_distance([0,0], {wide}) AS right_d, "
            + $"list_distance({wide}, {zero}) AS both_d, list_inner_product({wide}, [1,0]) AS left_dot, "
            + $"array_dot_product([1,0], {wide}) AS right_dot, list_dot_product({wide}, {wide}) AS both_dot, "
            + $"list_negative_inner_product({wide}, [1,0]) AS negative_dot, "
            + $"array_cosine_similarity({wide}, [1,0]) AS similarity, list_cosine_distance([1,0], {wide}) AS cosine_distance";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var name in new[] { "left_d", "right_d", "both_d" })
        {
            await Assert.That(row[name]).IsTypeOf<double>();
            await Assert.That(row[name]).IsEqualTo(Distance);
        }

        const double firstComponent = 3D;
        await Assert.That(row["left_dot"]).IsEqualTo(firstComponent);
        await Assert.That(row["right_dot"]).IsEqualTo(firstComponent);
        await Assert.That(row["both_dot"]).IsEqualTo(Square);
        await Assert.That(row["negative_dot"]).IsEqualTo(-firstComponent);
        await Assert.That(row["similarity"]).IsEqualTo(Cosine);
        await Assert.That(row["cosine_distance"]).IsEqualTo(1D - Cosine);
    }

    /// <summary>Converts values beyond ordinary integer and decimal ranges using DOUBLE semantics.</summary>
    /// <param name="type">SQL component type.</param>
    /// <param name="literal">Decimal input text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HugeInt, "-170141183460469231731687303715884105728")]
    [Arguments(UnsignedHugeInt, "340282366920938463463374607431768211455")]
    [Arguments(BigNum, "10000000000000000000000000000000000000000000")]
    [Arguments(WideDecimal, "999999999999999999999999999999999999.99")]
    public async Task ExtremeValuesUseDoubleConversion(string type, string literal)
    {
        const double factor = 2D;
        var number = double.Parse(literal, CultureInfo.InvariantCulture);
        var wide = $"[CAST('{literal}' AS {type})]";
        var sql = $"SELECT list_distance({wide}, [0]) AS left_d, list_distance([0], {wide}) AS right_d, "
            + $"array_distance({wide}, {wide}) AS equal_d, list_dot_product({wide}, [2]) AS left_dot, "
            + $"array_dot_product([2], {wide}) AS right_dot";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var expectedDistance = Math.Sqrt(number * number);
        await Assert.That(row["left_d"]).IsEqualTo(expectedDistance);
        await Assert.That(row["right_d"]).IsEqualTo(expectedDistance);
        await Assert.That(row["equal_d"]).IsEqualTo(0D);
        await Assert.That(row["left_dot"]).IsEqualTo(number * factor);
        await Assert.That(row["right_dot"]).IsEqualTo(number * factor);
    }

    /// <summary>Cross products also convert each component on both operand sides.</summary>
    /// <param name="type">Wide SQL component type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HugeInt)]
    [Arguments(UnsignedHugeInt)]
    [Arguments(BigNum)]
    [Arguments(WideDecimal)]
    public async Task CrossProductAcceptsWideElements(string type)
    {
        var sql = $"SELECT array_cross_product(CAST([1,0,0] AS {type}[]), [0,1,0]) AS left_v, "
            + $"array_cross_product([1,0,0], CAST([0,1,0] AS {type}[])) AS right_v, "
            + $"array_cross_product(CAST([1,0,0] AS {type}[]), CAST([0,1,0] AS {type}[])) AS both_v";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var name in new[] { "left_v", "right_v", "both_v" })
        {
            var result = (IList)row[name]!;
            await Assert.That(result.Count).IsEqualTo(Dimensions);
            await Assert.That(result[0]).IsEqualTo(0D);
            await Assert.That(result[1]).IsEqualTo(0D);
            await Assert.That(result[Last]).IsEqualTo(1D);
        }
    }
}
