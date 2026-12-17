// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Checks aware timestamp construction.</summary>
public sealed class TimestampZoneConstructorTests
{
    /// <summary>Checks epochs, components and named zones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstructsAwareTimestamps()
    {
        await Assert.That(SqlTemporalConstructor.Supports("MAKE_TIMESTAMPTX")).IsFalse();
        await Assert.That(SqlTemporalConstructor.Supports("MAKE_TIMESTAMP_NX")).IsFalse();
        await Assert.That(SqlTemporalConstructor.Supports("MAKE_TIMESTAMP_MX")).IsFalse();
        await Assert.That(SqlTemporalConstructor.Supports("MAKE_TIMESTAMQ")).IsFalse();
        await Assert.That(SqlTemporalConstructor.Supports("MAKE_TIMESTAMX")).IsFalse();
        const string sql = "SELECT make_timestamptz(0), make_timestamptz(-1), make_timestamptz(2024,1,1,0,0,0), "
            + "make_timestamptz(2024,1,1,0,0,0,'America/New_York'), make_timestamptz(NULL)";
        await GroupingAssertions.CheckAsync(
            sql,
            [[DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddTicks(-TimeSpan.TicksPerMicrosecond), new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2024, 1, 1, 5, 0, 0, TimeSpan.Zero), null]]);
        foreach (var invalidSql in new[] { "SELECT make_timestamptz(1,2)", "SELECT make_timestamptz(2024,1,1,0,0,0,'unknown-zone')", "SELECT make_timestamptz(9223372036854775807)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(invalidSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
