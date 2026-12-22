// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies exact ORC decimal decoding.</summary>
public sealed class OrcDecimalTests
{
    /// <summary>Preserves positive, negative and zero decimal significands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreservesExactValues()
    {
        const int decimalKind = 14;
        const int structKind = 12;
        const int dataKind = 1;
        const int scaleKind = 5;
        const int count = 3;
        const int scale = 2;
        await using var stream = OrcFixture.Create(
            count,
            [(structKind, [1], ["v"]), (decimalKind, [], [])],
            [(1, dataKind, [0x02, 1, 0]), (1, scaleKind, [0, 0, 0x04])],
            [(0, 0), (0, 0)]);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["v"]).IsEqualTo(new OrcDecimal(BigInteger.One, scale));
        await Assert.That(rows[1]["v"]).IsEqualTo(new OrcDecimal(BigInteger.MinusOne, scale));
        await Assert.That(rows[count - 1]["v"]).IsEqualTo(new OrcDecimal(BigInteger.Zero, scale));
    }

    /// <summary>Rejects truncated, oversized and trailing decimal varints.</summary>
    /// <param name="malformation">The malformed stream selection.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task RejectsMalformedSignificands(int malformation)
    {
        const int decimalKind = 14;
        const int structKind = 12;
        const int dataKind = 1;
        const int scaleKind = 5;
        const int maximumBytes = 256;
        const byte continuation = 128;
        var overflow = new byte[maximumBytes];
        Array.Fill(overflow, continuation);
        var data = malformation switch
        {
            0 => [continuation],
            1 => overflow,
            _ => [0, 0],
        };
        await using var stream = OrcFixture.Create(
            1,
            [(structKind, [1], ["v"]), (decimalKind, [], [])],
            [(1, dataKind, data), (1, scaleKind, [byte.MaxValue, 0])],
            [(0, 0), (0, 0)]);
        await Assert.ThrowsAsync<FormatException>(async () =>
        {
            await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        });
    }
}
