// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies the catalogue limit independently of the record count per block.</summary>
public sealed class AvroIndexLimitTests
{
    /// <summary>Rejects the first block beyond the supported index size.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsExcessiveBlocks()
    {
        const int maximumBlocks = 1_000_000;
        await using var sample = await AvroIndexFixture.OpenAsync(count: 1);
        var entry = (await AvroFile.ReadIndexAsync(sample)).Blocks[0];
        var bytes = sample.ToArray();
        var offset = checked((int)entry.Offset);
        var size = bytes.Length - offset;
        await using var stream = new MemoryStream(bytes.Length + (maximumBlocks * size));
        stream.Write(bytes);
        for (var index = 0; index < maximumBlocks; index++)
        {
            stream.Write(bytes.AsSpan(offset, size));
        }

        await Assert.That(async () => await AvroFile.ReadIndexAsync(stream)).Throws<InvalidDataException>();
    }
}
