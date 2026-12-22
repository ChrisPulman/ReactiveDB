// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks projection of ORC columns with empty data streams.</summary>
public sealed class OrcProjectionEmptyTests
{
    /// <summary>ORC byte type.</summary>
    private const int ByteKind = 1;

    /// <summary>ORC string type.</summary>
    private const int StringKind = 7;

    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 3;

    /// <summary>Reads a projected all-null column whose data stream is empty.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsAllNullColumn()
    {
        await using var stream = OrcFixture.Single(ByteKind, RowCount, [], present: [0xff, 0x00]);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        foreach (var row in rows)
        {
            await Assert.That(row["v"]).IsNull();
        }
    }

    /// <summary>Distinguishes empty strings from nulls when the projected data stream is empty.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsEmptyStringsAndNull()
    {
        // The first and third rows are present, with two zero-length values.
        await using var stream = OrcFixture.Single(StringKind, RowCount, [], present: [0xff, 0xa0], lengths: [0xfe, 0x00, 0x00]);
        var rows = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo(string.Empty);
        await Assert.That(rows[1]["v"]).IsNull();
        await Assert.That(rows[2]["v"]).IsEqualTo(string.Empty);
    }
}
