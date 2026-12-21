// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks variant array aggregation over window frames.</summary>
public sealed class SqlVariantWindowTests
{
    /// <summary>First non-null input.</summary>
    private const int First = 10;

    /// <summary>Second non-null input.</summary>
    private const int Second = 20;

    /// <summary>Input in the second partition.</summary>
    private const int Third = 30;

    /// <summary>Expected singleton null.</summary>
    private static readonly object?[] NullItem = [null];

    /// <summary>Expected null followed by the first input.</summary>
    private static readonly object?[] NullFirst = [null, First];

    /// <summary>Expected first and second inputs.</summary>
    private static readonly object?[] FirstSecond = [First, Second];

    /// <summary>Expected second input followed by null.</summary>
    private static readonly object?[] SecondNull = [Second, null];

    /// <summary>Expected pair of nulls.</summary>
    private static readonly object?[] NullPair = [null, null];

    /// <summary>Expected third input.</summary>
    private static readonly object?[] ThirdItem = [Third];

    /// <summary>Expected third input followed by null.</summary>
    private static readonly object?[] ThirdNull = [Third, null];

    /// <summary>Expected first input.</summary>
    private static readonly object?[] FirstItem = [First];

    /// <summary>Checks sliding bounds, null elements, and partition isolation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task SlidingPartitions()
    {
        const string sql = "SELECT VARIANT_GROUP_ARRAY(v) OVER w"
            + " FROM (VALUES (1,'a',NULL),(2,'a',10),(3,'a',20),(4,'a',NULL),"
            + " (5,'a',NULL),(6,'b',30),(7,'b',NULL)) t(id,g,v)"
            + " WINDOW w AS (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) ORDER BY id";
        return GroupingAssertions.CheckAsync(
            sql,
            [[Variant.Create(NullItem)],
             [Variant.Create(NullFirst)],
             [Variant.Create(FirstSecond)],
             [Variant.Create(SecondNull)],
             [Variant.Create(NullPair)],
             [Variant.Create(ThirdItem)],
             [Variant.Create(ThirdNull)]]);
    }

    /// <summary>Distinguishes an empty frame from a frame containing a SQL null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task EmptyAndNullFrames()
    {
        const string sql = "SELECT VARIANT_GROUP_ARRAY(v) OVER w"
            + " FROM (VALUES (1,'a',NULL),(2,'a',10),(3,'a',20),(4,'b',NULL),(5,'b',30)) t(id,g,v)"
            + " WINDOW w AS (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) ORDER BY id";
        return GroupingAssertions.CheckAsync(
            sql,
            [[null], [Variant.Create(NullItem)], [Variant.Create(FirstItem)],
             [null], [Variant.Create(NullItem)]]);
    }
}
