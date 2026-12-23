// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded expansion of complete raw LZO blocks in ORC metadata.</summary>
public sealed class OrcLzoBoundsTests
{
    /// <summary>Maximum expanded bytes for each fixture block.</summary>
    private const int BlockLimit = 16;

    /// <summary>Decoded length of the extended literal fixture.</summary>
    private const int ExtendedLiterals = 529;

    /// <summary>Decoded length of the extended match fixture.</summary>
    private const int ExtendedMatch = 548;

    /// <summary>Accepts literal and overlapping match blocks that fill the destination exactly.</summary>
    /// <param name="useMatch">Whether the final bytes are produced by a match.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AcceptsExactLimit(bool useMatch)
    {
        byte[] block = useMatch
            ? [0x15, 0x61, 0x61, 0x61, 0x61, 0x2a, 0x00, 0x00, 0x11, 0x00, 0x00]
            : [0x21, .. Name(BlockLimit), 0x11, 0x00, 0x00];
        var metadata = OrcFile.ReadMetadata(OrcLzoFixture.File(block, BlockLimit, BlockLimit));
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(new('a', BlockLimit));
    }

    /// <summary>Rejects complete literal and match instructions exceeding the output bound by one byte.</summary>
    /// <param name="useMatch">Whether the excess comes from a match.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsOneByteBeyondLimit(bool useMatch)
    {
        byte[] block = useMatch
            ? [0x15, 0x61, 0x61, 0x61, 0x61, 0x2b, 0x00, 0x00, 0x11, 0x00, 0x00]
            : [0x22, .. Name(BlockLimit + 1), 0x11, 0x00, 0x00];
        var file = OrcLzoFixture.File(block, BlockLimit + 1, BlockLimit);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Rejects complete extended literal and match lengths containing repeated zero extension bytes.</summary>
    /// <param name="useMatch">Whether the extended length describes a match.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsRepeatedZeroExtensions(bool useMatch)
    {
        byte[] block = useMatch
            ? [0x15, 0x61, 0x61, 0x61, 0x61, 0x20, 0x00, 0x00, 0x01, 0x00, 0x00, 0x11, 0x00, 0x00]
            : [0x00, 0x00, 0x00, 0x01, .. Name(ExtendedLiterals), 0x11, 0x00, 0x00];
        var decodedLength = useMatch ? ExtendedMatch : ExtendedLiterals;
        var file = OrcLzoFixture.File(block, decodedLength, BlockLimit);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Builds an ASCII name for literal runs.</summary>
    /// <param name="length">Number of literal bytes.</param>
    /// <returns>Name bytes.</returns>
    private static byte[] Name(int length)
    {
        var bytes = new byte[length];
        Array.Fill(bytes, (byte)'a');
        return bytes;
    }
}
