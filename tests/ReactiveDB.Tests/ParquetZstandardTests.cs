// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Managed compressed page verification.</summary>
public sealed class ParquetZstandardTests
{
    /// <summary>Checks compressed frames and malformed lengths.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Frames()
    {
        const int excessiveLength = 67_108_865;
        using var compressor = new ZstdSharp.Compressor();
        var data = new byte[4096];
        var frame = compressor.Wrap(data).ToArray();
        await Assert.That(ParquetZstandard.Decompress(frame, data.Length)).IsEquivalentTo(data);
        await Assert.That(ParquetZstandard.Decompress(compressor.Wrap([]).ToArray(), 0)).IsEmpty();
        await Assert.That(() => ParquetZstandard.Decompress(frame, data.Length + 1)).Throws<InvalidDataException>();
        await Assert.That(() => ParquetZstandard.Decompress(frame, data.Length - 1)).Throws<InvalidDataException>();
        await Assert.That(() => ParquetZstandard.Decompress(frame[..^1], data.Length)).Throws<InvalidDataException>();
        await Assert.That(() => ParquetZstandard.Decompress([.. frame, 0], data.Length)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetZstandard.Decompress([1], 0)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetZstandard.Decompress(null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetZstandard.Decompress([], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetZstandard.Decompress([], excessiveLength)).Throws<ArgumentOutOfRangeException>();
    }
}
