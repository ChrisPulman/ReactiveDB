// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Verifies infix named time zone conversion.</summary>
public sealed class AtTimeZoneTests
{
    /// <summary>Checks chaining and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Conversion()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT TIMESTAMP '2001-02-16 20:38:40' AT TIME ZONE 'America/Denver' AT TIME ZONE 'UTC', NULL AT TIME ZONE 'UTC', "
            + "TIMESTAMP '2001-02-16' AT TIME ZONE NULL",
            [[new DateTime(2001, 2, 17, 3, 38, 40, DateTimeKind.Unspecified), null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT (TIMESTAMP '2001-02-16 20:38:40' AT TIME ZONE ('U' || 'TC')) AT TIME ZONE 'UTC'",
            [[new DateTime(2001, 2, 16, 20, 38, 40, DateTimeKind.Unspecified)]]);
        foreach (var sql in new[] { "SELECT 1 AT TIME ZONE 'UTC'", "SELECT NULL AT WRONG ZONE 'UTC'", "SELECT NULL AT TIME WRONG 'UTC'", "SELECT TIMESTAMP '2001-02-16' AT TIME ZONE '0200'" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
