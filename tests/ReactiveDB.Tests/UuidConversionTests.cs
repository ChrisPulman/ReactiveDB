// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binary UUID conversions and extraction boundaries.</summary>
public sealed class UuidConversionTests
{
    /// <summary>Binary casts use network byte order and preserve nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryRoundTrip()
    {
        const string identifier = "00112233-4455-6677-8899-aabbccddeeff";
        var uuid = Guid.Parse(identifier);
        var blob = new Blob(Convert.FromHexString("00112233445566778899AABBCCDDEEFF"));
        await GroupingAssertions.CheckAsync(
            $"SELECT '{identifier}'::UUID::BLOB, '{identifier}'::UUID::BLOB::UUID, NULL::UUID::BLOB, NULL::BLOB::UUID",
            [[blob, uuid, null, null]]);
        foreach (var text in new[] { string.Empty, "1234", "12345678901234567" })
        {
            await GroupingAssertions.CheckAsync($"SELECT TRY_CAST('{text}'::BLOB AS UUID)", [[null]]);
        }

        await Assert.That(SqlUuidConversion.Blob(new())).IsNull();
        await Assert.That(SqlCast.Resolve("UUID")(blob)).IsEqualTo(uuid);
    }

    /// <summary>All version nibbles are reported, while timestamps require version seven.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Versions()
    {
        const int versions = 16;
        const int timestampVersion = 7;
        for (var version = 0; version < versions; version++)
        {
            var text = $"00000000-0000-{version:x}000-0000-000000000000";
            await GroupingAssertions.CheckAsync($"SELECT uuid_extract_version('{text}'::UUID)", [[version]]);
            if (version != timestampVersion)
            {
                await Assert.That(async () => await new Database().Current.QuerySql($"SELECT uuid_extract_timestamp('{text}')", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            }
        }

        await GroupingAssertions.CheckAsync(
            "SELECT uuid_extract_timestamp('0196f97a-db14-71c3-9132-9f0b1334466f'), uuid_extract_timestamp(NULL), uuid_extract_version(NULL)",
            [[new DateTimeOffset(2025, 5, 22, 19, 31, 40, 436, TimeSpan.Zero), null, null]]);
        foreach (var expression in new[] { "uuid_extract_timestamp(42)", "uuid_extract_version(42)", "uuid_extract_timestamp('bad')", "uuid_extract_version('bad')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
