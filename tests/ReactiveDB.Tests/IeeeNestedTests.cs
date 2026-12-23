// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE unary and adjacent-value functions inside typed collection lambdas.</summary>
public sealed class IeeeNestedTests
{
    /// <summary>Declared type column.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Number of source list elements.</summary>
    private const int Count = 3;

    /// <summary>Lambda calculations retain collection declarations, nulls and precision-specific values.</summary>
    /// <param name="type">Floating SQL input type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FLOAT")]
    [Arguments("DOUBLE")]
    public async Task TransformRetainsIeeePrecision(string type)
    {
        var sql = "SELECT LIST_TRANSFORM(v, x -> -x) AS negated, LIST_TRANSFORM(v, x -> SIGNBIT(-x)) AS signs,"
            + $" LIST_TRANSFORM(v, x -> NEXTAFTER(NEXTAFTER(x, CAST(1 AS {type})), CAST(1 AS {type}))) AS stepped"
            + $" FROM (SELECT CAST([0,1,NULL] AS {type}[]) AS v) source";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var negated = (IList)row["negated"]!;
        var signs = (IList)row["signs"]!;
        var stepped = (IList)row["stepped"]!;
        await Assert.That(negated.Count).IsEqualTo(Count);
        await Assert.That(stepped.Count).IsEqualTo(Count);
        await Assert.That((bool)signs[0]!).IsTrue();
        await Assert.That((bool)signs[1]!).IsTrue();
        await Assert.That(signs[Count - 1]).IsNull();
        await Assert.That(negated[Count - 1]).IsNull();
        await Assert.That(stepped[Count - 1]).IsNull();
        if (type == "FLOAT")
        {
            await Assert.That(negated[0]).IsTypeOf<float>();
            await Assert.That(float.IsNegative((float)negated[0]!)).IsTrue();
            await Assert.That(stepped[0]).IsEqualTo(float.BitIncrement(float.Epsilon));
            await Assert.That(stepped[1]).IsEqualTo(1F);
        }
        else
        {
            await Assert.That(negated[0]).IsTypeOf<double>();
            await Assert.That(double.IsNegative((double)negated[0]!)).IsTrue();
            await Assert.That(stepped[0]).IsEqualTo(double.BitIncrement(double.Epsilon));
            await Assert.That(stepped[1]).IsEqualTo(1D);
        }

        var arrayType = type == "FLOAT" ? "REAL[]" : "DOUBLE[]";
        var described = await new Database().Current.QuerySql($"DESCRIBE {sql}", CancellationToken.None).ToArrayAsync();
        await Assert.That(described[0][ColumnType]).IsEqualTo(arrayType);
        await Assert.That(described[1][ColumnType]).IsEqualTo("BOOLEAN[]");
        await Assert.That(described[Count - 1][ColumnType]).IsEqualTo(arrayType);
    }
}
