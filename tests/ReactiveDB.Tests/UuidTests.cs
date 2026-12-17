// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks UUID SQL functions.</summary>
public sealed class UuidTests
{
    /// <summary>Checks generation, versions, timestamp extraction and null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Values()
    {
        const int seven = 7;
        const int four = 4;
        const string sql = "SELECT uuid_extract_version(uuidv7()), uuid_extract_version('550e8400-e29b-41d4-a716-446655440000'), "
            + "uuid_extract_version(NULL), uuid_extract_timestamp(NULL), uuid_extract_timestamp('550e8400-e29b-41d4-a716-446655440000'), "
            + "uuid_extract_timestamp('00000000-0000-7000-8000-000000000000')";
        await GroupingAssertions.CheckAsync(sql, [[seven, four, null, null, null, DateTimeOffset.UnixEpoch]]);
    }

    /// <summary>Rejects malformed identifiers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT uuidv7(1)", "SELECT uuid_extract_version()", "SELECT uuid_extract_timestamp()",
            "SELECT uuid_extract_version('invalid')", "SELECT uuid_extract_timestamp('invalid')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
