// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks LZO literal run encodings through ORC metadata.</summary>
public sealed class OrcLzoLiteralTests
{
    /// <summary>Decodes initial, ordinary and extended literal runs at their boundaries.</summary>
    /// <param name="length">Number of literal bytes.</param>
    /// <param name="header">Hexadecimal literal instruction bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, "12")]
    [Arguments(2, "13")]
    [Arguments(3, "14")]
    [Arguments(4, "15")]
    [Arguments(238, "FF")]
    [Arguments(4, "01")]
    [Arguments(18, "0F")]
    [Arguments(19, "0001")]
    [Arguments(273, "00FF")]
    [Arguments(274, "000001")]
    [Arguments(529, "00000001")]
    [Arguments(784, "0000000001")]
    public async Task ReadsLiteralRun(int length, string header)
    {
        const int alphabetLength = 26;
        var characters = new char[length];
        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = (char)('a' + (index % alphabetLength));
        }

        var expected = new string(characters);
        byte[] block = [.. Convert.FromHexString(header), .. Encoding.ASCII.GetBytes(expected), 0x11, 0x00, 0x00];
        var file = OrcLzoFixture.File(block, length);
        var actual = OrcFile.ReadMetadata(file).Types[0].FieldNames[0];
        await Assert.That(actual).IsEqualTo(expected);
    }
}
