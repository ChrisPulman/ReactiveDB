// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks chained LZO state transitions across literals, matches and trailing bytes.</summary>
public sealed class OrcLzoStateTests
{
    /// <summary>Chained matches return to state zero before long literals and transition through trailing states two and one.</summary>
    /// <param name="first">The nineteen-byte long literal run.</param>
    /// <param name="second">The twenty-byte long literal run.</param>
    /// <param name="expected">Independently expanded field name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("abcdefghijklmnopqrs", "ABCDEFGHIJKLMNOPQRST", "wxyzzzzabcdefghijklmnopqrssssABCDEFGHIJKLMNOPQRSTTTTuvuvvvvXXX")]
    [Arguments("0123456789012345678", "zyxwvutsrqponmlkjihg", "wxyzzzz0123456789012345678888zyxwvutsrqponmlkjihgggguvuvvvvXXX")]
    public async Task LongLiteralsAndTrailingStates(string first, string second, string expected)
    {
        byte[] block = [
            21, .. "wxyz"u8,
            64, 0,
            0, 1, .. Encoding.ASCII.GetBytes(first),
            64, 0,
            0, 2, .. Encoding.ASCII.GetBytes(second),
            66, 0, .. "uv"u8,
            4, 0,
            65, 0, (byte)'X',
            0, 0,
            0x11, 0, 0,
        ];
        var file = OrcLzoFixture.File(block, expected.Length);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
    }
}
