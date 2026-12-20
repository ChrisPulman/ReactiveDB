// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Rejects corrupt overflow chains in WITHOUT ROWID index records.</summary>
public sealed class SqliteIndexOverflowErrorTests
{
    /// <summary>Rejects missing, out-of-range, cyclic and trailing overflow links.</summary>
    /// <param name="corruption">The malformed chain to construct.</param>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task RejectsMalformedOverflowChain(int corruption)
    {
        const int cycle = 2;
        const int pageSize = 512;
        const int firstPointerOffset = 1020;
        var bytes = SqliteIndexFixtures.Overflow();
        var firstPage = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(firstPointerOffset, sizeof(uint)));
        if (corruption == 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(firstPointerOffset, sizeof(uint)), 0);
        }
        else if (corruption == 1)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(firstPointerOffset, sizeof(uint)), (uint)((bytes.Length / pageSize) + 1));
        }
        else if (corruption == cycle)
        {
            var offset = checked(((int)firstPage - 1) * pageSize);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset, sizeof(uint)), firstPage);
        }
        else
        {
            var page = firstPage;
            while (true)
            {
                var offset = checked(((int)page - 1) * pageSize);
                var next = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, sizeof(uint)));
                if (next == 0)
                {
                    BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset, sizeof(uint)), firstPage);
                    break;
                }

                page = next;
            }
        }

        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () =>
        {
            await foreach (var row in snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<InvalidDataException>();
    }
}
