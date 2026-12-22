// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL interpolation with temporal coordinates and window clauses.</summary>
public sealed class FillWindowTests
{
    /// <summary>Fills duplicate dates within each partition before qualification.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DateCoordinatesRespectPartitionsAndQualification()
    {
        const string sql = "SELECT id, FILL(v ORDER BY x) OVER (PARTITION BY g ORDER BY id DESC) AS filled "
            + "FROM (VALUES (1,1,DATE '2024-01-01',10), (1,2,DATE '2024-01-02',NULL), "
            + "(1,3,DATE '2024-01-02',NULL), (1,4,DATE '2024-01-03',30), "
            + "(2,5,DATE '2024-01-01',0), (2,6,DATE '2024-01-02',NULL), "
            + "(2,7,DATE '2024-01-03',80)) t(g,id,x,v) QUALIFY v IS NULL ORDER BY id";
        const int secondId = 2;
        const int thirdId = 3;
        const int sixthId = 6;
        const int firstInterpolated = 20;
        const int secondInterpolated = 40;
        await GroupingAssertions.CheckAsync(sql, [[secondId, firstInterpolated], [thirdId, firstInterpolated], [sixthId, secondInterpolated]]);
    }

    /// <summary>Uses timestamp spacing rather than row position for decimal samples.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TimestampCoordinatesUseSubsecondSpacing()
    {
        const string sql = "SELECT id, FILL(v) OVER (ORDER BY x) AS filled FROM "
            + "(VALUES (1,TIMESTAMP '2024-01-01 00:00:00.000000',0.0), "
            + "(2,TIMESTAMP '2024-01-01 00:00:00.000001',NULL), "
            + "(3,TIMESTAMP '2024-01-01 00:00:00.000004',40.0)) t(id,x,v) ORDER BY id";
        const int secondId = 2;
        const int thirdId = 3;
        const decimal middle = 10M;
        const decimal last = 40M;
        await GroupingAssertions.CheckAsync(sql, [[1, 0M], [secondId, middle], [thirdId, last]]);
    }

    /// <summary>Ordering by a hidden key follows qualification without losing source positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenOrderAfterQualification()
    {
        const int high = 30;
        const int low = 20;
        const string sql = "SELECT fill(v) OVER (ORDER BY x) AS reading FROM "
            + "(VALUES (0,10),(1,NULL),(2,NULL),(3,40)) t(x,v) QUALIFY v IS NULL AND reading > 0 ORDER BY x DESC";
        await GroupingAssertions.CheckAsync(sql, [[high], [low]]);
    }

    /// <summary>Checks decimal and offset coordinates including a missing sample at the last anchor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CoordinateDomains()
    {
        const int high = 2;
        var last = ExactDecimal.Parse("2.0");
        var first = ExactDecimal.Parse("1.0");
        await Assert.That(FillProbe.At([first, last, last], [1, null, high], 1)).IsEqualTo((object)high);
        var axis = new object?[] { TimeWithOffset.Parse("10:00+01"), TimeWithOffset.Parse("11:00+01"), TimeWithOffset.Parse("12:00+01") };
        await Assert.That(FillProbe.At(axis, [0, null, high], 1)).IsEqualTo((object)1);
    }
}
