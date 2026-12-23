// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks distant three-byte matches after a long literal run.</summary>
public sealed class OrcLzoDistantTests
{
    /// <summary>History length including the furthest encoded match.</summary>
    private const int HistoryLength = 3072;

    /// <summary>Minimum state-four match distance.</summary>
    private const int MinimumDistance = 2049;

    /// <summary>Number of copied bytes in a state-four short opcode.</summary>
    private const int MatchLength = 3;

    /// <summary>Distance and trailing-literal bit shift.</summary>
    private const int OffsetShift = 2;

    /// <summary>Mask of trailing literal count.</summary>
    private const int TrailingMask = 3;

    /// <summary>LZO end-of-stream opcode.</summary>
    private const byte EndMarker = 0x11;

    /// <summary>Every short opcode copies from distant history and preserves its trailing literals.</summary>
    /// <param name="opcode">State-four match instruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)1)]
    [Arguments((byte)2)]
    [Arguments((byte)3)]
    [Arguments((byte)4)]
    [Arguments((byte)5)]
    [Arguments((byte)6)]
    [Arguments((byte)7)]
    [Arguments((byte)8)]
    [Arguments((byte)9)]
    [Arguments((byte)10)]
    [Arguments((byte)11)]
    [Arguments((byte)12)]
    [Arguments((byte)13)]
    [Arguments((byte)14)]
    [Arguments((byte)15)]
    public async Task StateFourMatchesAtDistantOffsets(byte opcode)
    {
        var history = History();
        byte[] tail = [(byte)'x', (byte)'y', (byte)'z'];
        foreach (var highOffset in new byte[] { 0, byte.MaxValue })
        {
            var distance = MinimumDistance + (opcode >> OffsetShift) + (highOffset << OffsetShift);
            var trailing = opcode & TrailingMask;
            var block = new List<byte>(OrcLzoFixture.Literals(history)) { opcode, highOffset };
            for (var index = 0; index < trailing; index++)
            {
                block.Add(tail[index]);
            }

            block.Add(EndMarker);
            block.Add(0);
            block.Add(0);
            var expected = Encoding.ASCII.GetString(history)
                + Encoding.ASCII.GetString(history, history.Length - distance, MatchLength)
                + Encoding.ASCII.GetString(tail, 0, trailing);
            var file = OrcLzoFixture.File(block.ToArray(), history.Length + MatchLength + trailing);
            var metadata = OrcFile.ReadMetadata(file);
            await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
        }
    }

    /// <summary>Creates printable history with varying nearby bytes.</summary>
    /// <returns>History for independent match vectors.</returns>
    private static byte[] History()
    {
        const int stride = 7;
        const int period = 31;
        const int letters = 26;
        var history = new byte[HistoryLength];
        for (var index = 0; index < history.Length; index++)
        {
            history[index] = (byte)('A' + (((index * stride) + (index / period)) % letters));
        }

        return history;
    }
}
