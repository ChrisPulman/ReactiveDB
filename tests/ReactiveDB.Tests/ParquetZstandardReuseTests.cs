// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent frames when compression state is reused.</summary>
public sealed class ParquetZstandardReuseTests
{
    /// <summary>Checks differing page sizes against a fresh compressor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentFrames()
    {
        using var compressor = new ParquetZstandard.Encoder();
        const int smallPage = 1024;
        const int largePage = 65_536;
        const int tailPage = 128;
        const byte value = 42;
        foreach (var length in new[] { 0, 1, smallPage, largePage, tailPage, 0 })
        {
            var data = new byte[length];
            data.AsSpan().Fill(value);
            var actual = compressor.Compress(data);
            using var independent = new ZstdSharp.Compressor();
            await Assert.That(actual).IsEquivalentTo(independent.Wrap(data).ToArray());
            await Assert.That(ParquetZstandard.Decompress(actual, length)).IsEquivalentTo(data);
        }
    }

    /// <summary>Checks both required compression inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiredInputs()
    {
        using var compressor = new ParquetZstandard.Encoder();
        await Assert.That(() => compressor.Compress(null!)).Throws<ArgumentNullException>();
        const int oversized = 67_108_865;
        await Assert.That(() => compressor.Compress(new byte[oversized])).Throws<ArgumentOutOfRangeException>();
    }
}
