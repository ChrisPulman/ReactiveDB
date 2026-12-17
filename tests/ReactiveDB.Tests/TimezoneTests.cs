// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks named-zone conversions and daylight-saving transitions.</summary>
public sealed class TimezoneTests
{
    /// <summary>Converts wall timestamps to absolute instants and back.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NamedZones()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT timezone('America/Denver', TIMESTAMP '2001-02-16 20:38:40'), "
            + "timezone('America/Denver',TIMESTAMP '2001-07-16 20:38:40'), timezone('Asia/Kolkata',TIMESTAMP '2001-02-16 20:38:40')",
            [[new DateTimeOffset(2001, 2, 17, 3, 38, 40, TimeSpan.Zero), new DateTimeOffset(2001, 7, 17, 2, 38, 40, TimeSpan.Zero), new DateTimeOffset(2001, 2, 16, 15, 8, 40, TimeSpan.Zero)]]);
        await GroupingAssertions.CheckAsync(
            "SELECT timezone('America/Denver',timezone('UTC',TIMESTAMP '2001-02-17 03:38:40')), "
            + "timezone('UTC',timezone('America/Denver',TIMESTAMP '2001-07-16 20:38:40'))",
            [[new DateTime(2001, 2, 16, 20, 38, 40, DateTimeKind.Unspecified), new DateTime(2001, 7, 17, 2, 38, 40, DateTimeKind.Unspecified)]]);
    }

    /// <summary>Resolves overlap and gap timestamps using the standard offset.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task Transitions() =>
        GroupingAssertions.CheckAsync(
            "SELECT timezone('America/New_York',TIMESTAMP '2024-11-03 01:30:00'), timezone('America/New_York',TIMESTAMP '2024-03-10 02:30:00')",
            [[new DateTimeOffset(2024, 11, 3, 6, 30, 0, TimeSpan.Zero), new DateTimeOffset(2024, 3, 10, 7, 30, 0, TimeSpan.Zero)]]);

    /// <summary>Propagates nulls and validates zone, type and arity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Validation()
    {
        await GroupingAssertions.CheckAsync("SELECT timezone(NULL,1), timezone('UTC',NULL)", [[null, null]]);
        foreach (var sql in new[]
        {
            "SELECT timezone('UTC')",
            "SELECT timezone('No/Such_Zone',TIMESTAMP '2024-01-01')",
            "SELECT timezone('0200',TIMESTAMP '2024-01-01')",
            "SELECT timezone(1,TIMESTAMP '2024-01-01')",
            "SELECT timezone('UTC',1)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
