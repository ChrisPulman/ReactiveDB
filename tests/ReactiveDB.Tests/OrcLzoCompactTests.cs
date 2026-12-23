// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks compact LZO matches inside ORC metadata blocks.</summary>
public sealed class OrcLzoCompactTests
{
    /// <summary>Largest distance representable by a compact match.</summary>
    private const int MaximumDistance = 2048;

    /// <summary>Length of the longest compact match.</summary>
    private const int MatchLength = 8;

    /// <summary>Number of letters in the generated ASCII pattern.</summary>
    private const int AlphabetLength = 26;

    /// <summary>Decodes short-distance matches with overlap and trailing literals.</summary>
    /// <param name="hex">Complete independently specified LZO block.</param>
    /// <param name="expected">Expected decoded field name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12414000110000", "AAAA")]
    [Arguments("1241E000110000", "AAAAAAAAA")]
    [Arguments("14414243E800110000", "ABCABCABCAB")]
    [Arguments("14414243EA005859110000", "ABCABCABCABXY")]
    [Arguments("14414243EB0058595A110000", "ABCABCABCABXYZ")]
    [Arguments("1A414243444546474849E001110000", "ABCDEFGHIABCDEFGH")]
    public async Task ShortDistanceMatches(string hex, string expected)
    {
        var block = Convert.FromHexString(hex);
        var file = OrcLzoFixture.File(block, expected.Length);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
    }

    /// <summary>Uses both distance bit fields to refer back exactly 2048 bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaximumCompactDistance()
    {
        var prefix = new byte[MaximumDistance];
        for (var index = 0; index < prefix.Length; index++)
        {
            prefix[index] = (byte)('A' + (index % AlphabetLength));
        }

        var literals = OrcLzoFixture.Literals(prefix);
        byte[] block = [.. literals, 0xfc, 0xff, 0x11, 0, 0];
        var text = Encoding.ASCII.GetString(prefix);
        var expected = text + text[..MatchLength];
        var file = OrcLzoFixture.File(block, expected.Length);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
    }
}
