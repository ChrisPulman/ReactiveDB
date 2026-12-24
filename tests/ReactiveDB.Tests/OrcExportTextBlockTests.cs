// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed UTF-8 block boundaries and stripe buffer reuse.</summary>
public sealed class OrcExportTextBlockTests
{
    /// <summary>Smallest allowed compression block.</summary>
    private const int BlockSize = 1024;

    /// <summary>Round trips multibyte text crossing blocks then progressively smaller stripes.</summary>
    /// <param name="compression">Compression codec.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task Utf8BoundariesAndShortStripesRoundTrip(OrcCompression compression)
    {
        const int repeats = 5;
        var boundary = $"{new string('a', BlockSize - 1)}😀é界";
        var large = string.Concat(Enumerable.Repeat(boundary, repeats));
        object?[][] rows = [[large], ["é"], [string.Empty], [null], ["尾😀"]];
        OrcColumn[] columns = [new("text", OrcColumnKind.String)];
        var options = new OrcWriteOptions { Compression = compression, BlockSize = BlockSize, StripeRows = 1 };
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), options, CancellationToken.None);
        output.Position = 0;
        var actual = await OrcFile.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(actual[index]["text"]).IsEqualTo(rows[index][0]);
        }

        await Assert.That(output.CanRead).IsTrue();
    }

    /// <summary>Preserves two-, three- and four-byte sequences straddling a single boundary.</summary>
    /// <param name="suffix">Multibyte sequence crossing the physical block boundary.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("é")]
    [Arguments("界")]
    [Arguments("😀")]
    public async Task MultibyteCharactersCanCrossBlockBoundary(string suffix)
    {
        var text = $"{new string('x', BlockSize - 1)}{suffix}end";
        object?[][] rows = [[text]];
        OrcColumn[] columns = [new("v", OrcColumnKind.String)];
        var options = new OrcWriteOptions { Compression = OrcCompression.Zlib, BlockSize = BlockSize, StripeRows = 1 };
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), options, CancellationToken.None);
        output.Position = 0;
        var row = await OrcFile.ReadAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(text);
    }
}
