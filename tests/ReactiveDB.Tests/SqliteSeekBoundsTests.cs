// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises index prefix comparison and legacy schema handling.</summary>
public sealed class SqliteSeekBoundsTests
{
    /// <summary>Checks record width before comparing even an unbounded endpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsShortRecord()
    {
        var bounds = new SqliteSeekBounds([("BINARY", false)], Encoding.UTF8, [], []);
        await Assert.That(() => bounds.Order([], bounds.Upper)).Throws<InvalidDataException>();
    }

    /// <summary>Seeks legacy schema records with a linked cursor and a 32-bit integer input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LegacyOrderingAndLinkedReplay()
    {
        const int FormatLastByte = 47;
        const byte Legacy = 3;
        var data = SqliteSeekFixture.Values();
        data[FormatLastByte] = Legacy;
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using var stream = new MemoryStream(data);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, operation.Token);
        var count = 0;
        await foreach (var row in snapshot.SeekIndexAsync("ix_types", [0], operation.Token).WithCancellation(enumeration.Token))
        {
            await Assert.That(row[0]).IsEqualTo(0L);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
    }
}
