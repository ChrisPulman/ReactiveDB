// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Parquet Brotli page fixtures.</summary>
public sealed class ParquetBrotliTests
{
    /// <summary>Checks interoperability and empty pages.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        const int size = 4096;
        var data = Encoding.UTF8.GetBytes($"{new string('a', size)}page");
        var compressed = ParquetBrotli.Compress(data);
        await Assert.That(ParquetBrotli.Decompress(compressed, data.Length)).IsEquivalentTo(data);
        await using var input = new MemoryStream(compressed);
        await using var decoder = new BrotliStream(input, CompressionMode.Decompress);
        await using var output = new MemoryStream();
        await decoder.CopyToAsync(output);
        await Assert.That(output.ToArray()).IsEquivalentTo(data);
        await Assert.That(ParquetBrotli.Decompress(ParquetBrotli.Compress([]), 0)).IsEmpty();
    }

    /// <summary>Rejects truncated, trailing, invalid and incorrectly sized data.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var data = "hello world"u8.ToArray();
        var compressed = ParquetBrotli.Compress(data);
        for (var length = 0; length < compressed.Length; length++)
        {
            var truncated = compressed[..length];
            await Assert.That(() => ParquetBrotli.Decompress(truncated, data.Length)).Throws<InvalidDataException>();
        }

        await Assert.That(() => ParquetBrotli.Decompress([.. compressed, 0], data.Length)).Throws<InvalidDataException>();
        await Assert.That(() => ParquetBrotli.Decompress([.. compressed, .. compressed], data.Length)).Throws<InvalidDataException>();
        await Assert.That(() => ParquetBrotli.Decompress(compressed, data.Length - 1)).Throws<InvalidDataException>();
        await Assert.That(() => ParquetBrotli.Decompress(compressed, data.Length + 1)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetBrotli.Decompress([byte.MaxValue], 0)).Throws<InvalidDataException>();
        await Assert.That(static () => ParquetBrotli.Decompress(null!, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetBrotli.Decompress([], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetBrotli.Compress(null!)).Throws<ArgumentNullException>();
    }
}
