// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks short LZO matches after one to three trailing literals.</summary>
public sealed class OrcLzoShortTests
{
    /// <summary>Number of short-match opcodes.</summary>
    private const int OpcodeCount = 16;

    /// <summary>Decoded copies for each prior state and short-match distance one through four.</summary>
    private static readonly string[] Matches =
    [
        "xx", "Hx", "HH", "HH",
        "yy", "xy", "Hx", "HH",
        "zz", "yz", "xy", "Hx",
    ];

    /// <summary>All short opcodes copy two bytes and preserve their trailing literal counts.</summary>
    /// <param name="state">Number of trailing literals before the short opcode.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task ShortOpcodesAfterTrailingLiterals(int state)
    {
        const int literalHeader = 25;
        const int matchOpcode = 64;
        const int distanceCount = 4;
        for (var opcode = 0; opcode < OpcodeCount; opcode++)
        {
            var prior = "xyz"[..state];
            const int tailMask = 3;
            var trailing = "pqr"[..(opcode & tailMask)];
            var encoded = new List<byte> { literalHeader };
            encoded.AddRange("ABCDEFGH"u8.ToArray());
            encoded.Add((byte)(matchOpcode + state));
            encoded.Add(0);
            encoded.AddRange(System.Text.Encoding.ASCII.GetBytes(prior));
            encoded.Add((byte)opcode);
            encoded.Add(0);
            encoded.AddRange(System.Text.Encoding.ASCII.GetBytes(trailing));
            encoded.AddRange([0x11, 0, 0]);
            var copied = Matches[((state - 1) * distanceCount) + (opcode >> 2)];
            var expected = $"ABCDEFGHHHH{prior}{copied}{trailing}";
            var file = OrcLzoFixture.File(encoded.ToArray(), expected.Length);
            var metadata = OrcFile.ReadMetadata(file);
            await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
        }
    }

    /// <summary>A previous long match supplies history for a short match at the full 1024-byte distance.</summary>
    /// <param name="trailing">Number of literals following the short match.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task ShortMatchAtMaximumDistance(int trailing)
    {
        const int matchLength = 1023;
        const int header = 21;
        const int extendedMatch = 32;
        const int extensionFinal = 225;
        const int shortOpcode = 12;
        var suffix = "pqr"[..trailing];
        var encoded = new List<byte> { header };
        encoded.AddRange("ABCD"u8.ToArray());
        encoded.AddRange([extendedMatch, 0, 0, 0, extensionFinal, 1, 0, (byte)'x']);
        encoded.Add((byte)(shortOpcode + trailing));
        encoded.Add(byte.MaxValue);
        encoded.AddRange(System.Text.Encoding.ASCII.GetBytes(suffix));
        encoded.AddRange([0x11, 0, 0]);
        var expected = $"ABCD{new string('D', matchLength)}xDD{suffix}";
        var file = OrcLzoFixture.File(encoded.ToArray(), expected.Length);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
    }
}
