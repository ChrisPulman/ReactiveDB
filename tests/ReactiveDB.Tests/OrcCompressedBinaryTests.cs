// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed ORC binary values and their lifetime.</summary>
public sealed class OrcCompressedBinaryTests
{
    /// <summary>Reads large repeating binary values without changing retained results.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task RetainedBinaryValues(int codec)
    {
        const int binaryKind = 8;
        const int entrySize = 65_536;
        const int count = 3;
        byte[] markers = [0x31, 0x82, 0xe3];
        var expected = new byte[count][];
        var data = new byte[count * entrySize];
        for (var i = 0; i < count; i++)
        {
            expected[i] = new byte[entrySize];
            Array.Fill(expected[i], markers[i]);
            expected[i].CopyTo(data, i * entrySize);
        }

        // RLEv1: three equal unsigned lengths, each 65,536 bytes.
        byte[] lengths = [0, 0, 0x80, 0x80, 0x04];
        byte[] retained;
        await using (var stream = OrcFixture.Single(binaryKind, count, data, lengths: lengths, codec: codec))
        await using (var reader = OrcFile.ReadAsync(stream, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            retained = (byte[])reader.Current["v"]!;
            await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();

            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            var second = (byte[])reader.Current["v"]!;
            await Assert.That(second.SequenceEqual(expected[1])).IsTrue();
            second[0] = 0;
            await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();

            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            var third = (byte[])reader.Current["v"]!;
            await Assert.That(third.SequenceEqual(expected[2])).IsTrue();
            await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();
            await Assert.That(await reader.MoveNextAsync()).IsFalse();
        }

        await Assert.That(retained.SequenceEqual(expected[0])).IsTrue();
    }
}
