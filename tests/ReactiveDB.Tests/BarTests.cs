// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests numeric Unicode bars.</summary>
public sealed class BarTests
{
    /// <summary>Checks fractional blocks, bounds, defaults and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Render()
    {
        const int defaultWidth = 80;
        await GroupingAssertions.CheckAsync(
            "SELECT bar(5,0,20,10), bar(0,0,10,3), bar(20,0,10,3), bar(1,0,1,1.125), bar(1,0,1,1.25), bar(1,0,1,1.375), bar(1,0,1,1.5), "
            + "bar(1,0,1,1.625), bar(1,0,1,1.75), bar(1,0,1,1.875), bar(1,0,1,2)",
            [["██▌       ", "   ", "███", "█▏", "█▎", "█▍", "█▌", "█▋", "█▊", "█▉", "██"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT bar(1,0,1), bar(NULL,0,1,2), bar(1,NULL,1,2), bar(1,0,NULL,2), bar(1,0,1,NULL), bar(10,10,10,2), bar(40,20,0,2)",
            [[new string('█', defaultWidth), null, null, null, null, "  ", "██"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT bar('nan'::double,0,1,2), bar(1,'nan'::double,1,2), bar(1,0,'nan'::double,2), bar(1,0,'infinity'::double,2)",
            [["  ", "  ", "  ", "  "]]);
    }

    /// <summary>Rejects invalid argument counts and widths.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT bar(1,2)", "SELECT bar(1,2,3,4,5)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        foreach (var sql in new[] { "SELECT bar(1,0,1,0.99)", "SELECT bar(1,0,1,1001)", "SELECT bar(1,0,1,'nan'::double)", "SELECT bar(1,'-infinity'::double,10,2)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
        }
    }
}
