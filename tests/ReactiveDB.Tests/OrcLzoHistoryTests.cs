// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks every LZO match family rejects references outside the current compressed block.</summary>
public sealed class OrcLzoHistoryTests
{
    /// <summary>Nonzero declared output length used by malformed fixtures.</summary>
    private const int DecodedLength = 8;

    /// <summary>Short matches after trailing literals cannot read before the current block output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TwoByteMatchCannotReadOriginalPrefix()
    {
        byte[] block = [18, 97, 0, 1, 17, 0, 0];
        var file = OrcLzoFixture.File(block, DecodedLength);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Three-byte state-four matches require their full distant history within the same block.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StateFourMatchCannotReadBeforeBlock()
    {
        byte[] block = [21, 97, 98, 99, 100, 0, 0, 17, 0, 0];
        var file = OrcLzoFixture.File(block, DecodedLength);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Compact matches cannot treat bytes from an earlier original ORC block as history.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompactMatchCannotReadOriginalPrefix()
    {
        byte[] block = [18, 97, 64, 1, 17, 0, 0];
        var file = OrcLzoFixture.File(block, DecodedLength);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Medium-distance matches validate history after decoding their little-endian offsets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MediumMatchCannotReadOriginalPrefix()
    {
        byte[] block = [18, 97, 33, 4, 0, 17, 0, 0];
        var file = OrcLzoFixture.File(block, DecodedLength);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Long-distance match variants cannot refer to history outside this block.</summary>
    /// <param name="highOffset">Whether the high distance bit is set.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LongMatchCannotReadBeforeBlock(bool highOffset)
    {
        const byte low = 17;
        const byte high = 25;
        byte[] block = [18, 97, highOffset ? high : low, 4, 0, 17, 0, 0];
        var file = OrcLzoFixture.File(block, DecodedLength);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }
}
