// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reader logical conversions through recursive named records and aliases.</summary>
public sealed class AvroResolvedLogicalRecordTests
{
    /// <summary>Unix epoch year.</summary>
    private const int EpochYear = 1970;

    /// <summary>Writer record with a nullable recursive reference.</summary>
    private const string Writer = "{\"type\":\"record\",\"name\":\"Node\",\"fields\":["
        + "{\"name\":\"day\",\"type\":\"int\"},{\"name\":\"next\",\"type\":[\"null\",\"Node\"]}]}";

    /// <summary>Reader renames the record and fields while interpreting days logically.</summary>
    private const string Reader = "{\"type\":\"record\",\"name\":\"Event\",\"aliases\":[\"Node\"],\"fields\":["
        + "{\"name\":\"date\",\"aliases\":[\"day\"],\"type\":{\"type\":\"int\",\"logicalType\":\"date\"}},"
        + "{\"name\":\"successor\",\"aliases\":[\"next\"],\"type\":[\"null\",\"Event\"]}]}";

    /// <summary>Reader aliases and logical conversions apply at every recursive occurrence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecursiveNamedAliasesConvertEveryRecord()
    {
        IReadOnlyDictionary<string, object?> tail = new Dictionary<string, object?> { ["day"] = 1, ["next"] = null };
        IReadOnlyDictionary<string, object?> head = new Dictionary<string, object?> { ["day"] = 0, ["next"] = tail };
        var result = await AvroLogicalResolutionFixture.ResolveAsync(Writer, Reader, head);
        await Assert.That(result["date"]).IsEqualTo(new DateOnly(EpochYear, 1, 1));
        await Assert.That(result.ContainsKey("day")).IsFalse();
        var next = (IReadOnlyDictionary<string, object?>)result["successor"]!;
        const int secondDay = 2;
        await Assert.That(next["date"]).IsEqualTo(new DateOnly(EpochYear, 1, secondDay));
        await Assert.That(next["successor"]).IsNull();
        await Assert.That(next.ContainsKey("next")).IsFalse();
    }

    /// <summary>A recursive reader logical field may be renamed without renaming the record itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FieldAliasRetainsLogicalConversionAtNullTail()
    {
        const string reader = "{\"type\":\"record\",\"name\":\"Node\",\"fields\":["
            + "{\"name\":\"date\",\"aliases\":[\"day\"],\"type\":{\"type\":\"int\",\"logicalType\":\"date\"}},"
            + "{\"name\":\"next\",\"type\":[\"null\",\"Node\"]}]}";
        IReadOnlyDictionary<string, object?> input = new Dictionary<string, object?> { ["day"] = -1, ["next"] = null };
        var result = await AvroLogicalResolutionFixture.ResolveAsync(Writer, reader, input);
        const int year = 1969;
        const int month = 12;
        const int day = 31;
        await Assert.That(result["date"]).IsEqualTo(new DateOnly(year, month, day));
        await Assert.That(result["next"]).IsNull();
    }
}
