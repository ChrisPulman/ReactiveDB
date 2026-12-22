// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inferred temporal series arguments from nullable outer rows.</summary>
public sealed class SqlInferredSeriesNullTests
{
    /// <summary>Identifier for the row with a null stop.</summary>
    private const int NullStop = 2;

    /// <summary>Identifier for the row with a null interval.</summary>
    private const int NullInterval = 3;

    /// <summary>Identifier for the row whose interval points away from the stop.</summary>
    private const int OppositeDirection = 4;

    /// <summary>Identifier for the row with a valid interval.</summary>
    private const int Valid = 5;

    /// <summary>Position of the second generated value.</summary>
    private const long SecondPosition = 2L;

    /// <summary>Preserves outer rows for null arguments and empty ranges, and numbers generated values.</summary>
    /// <param name="type">Temporal type of both endpoints.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE")]
    [Arguments("TIMESTAMP")]
    public async Task LeftJoinUsesNullableOuterArguments(string type)
    {
        var first = DateTime.Parse("2024-01-01", System.Globalization.CultureInfo.InvariantCulture);
        var second = DateTime.Parse("2024-01-02", System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(
            "SELECT t.n,g.i,g.p FROM (VALUES "
            + $"(1,CAST(NULL AS {type}),{type} '2024-01-03',INTERVAL '1 day'),"
            + $"(2,{type} '2024-01-01',CAST(NULL AS {type}),INTERVAL '1 day'),"
            + $"(3,{type} '2024-01-01',{type} '2024-01-03',CAST(NULL AS INTERVAL)),"
            + $"(4,{type} '2024-01-03',{type} '2024-01-01',INTERVAL '1 day'),"
            + $"(5,{type} '2024-01-01',{type} '2024-01-03',INTERVAL '1 day')) t(n,a,b,s) "
            + "LEFT JOIN LATERAL range(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ON TRUE ORDER BY t.n,g.p",
            [[1, null, null], [NullStop, null, null], [NullInterval, null, null], [OppositeDirection, null, null], [Valid, first, 1L], [Valid, second, SecondPosition]]);
    }
}
