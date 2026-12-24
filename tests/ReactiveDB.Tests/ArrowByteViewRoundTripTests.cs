// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round trips Arrow byte views through IPC streams and files.</summary>
public sealed class ArrowByteViewRoundTripTests
{
    /// <summary>UTF-8 view column name.</summary>
    private const string TextColumn = "text";

    /// <summary>Plain scalar column name.</summary>
    private const string NumberColumn = "number";

    /// <summary>Binary view column name.</summary>
    private const string BinaryColumn = "binary";

    /// <summary>Index of the UTF-8 view field.</summary>
    private const int TextIndex = 0;

    /// <summary>Index of the plain scalar field.</summary>
    private const int NumberIndex = 1;

    /// <summary>Index of the binary view field.</summary>
    private const int BinaryIndex = 2;

    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 5;

    /// <summary>Scalar paired with the external byte views.</summary>
    private const int ExternalNumber = 2;

    /// <summary>Scalar paired with the empty byte views.</summary>
    private const int EmptyNumber = 3;

    /// <summary>Scalar paired with the multibyte text.</summary>
    private const int MultibyteNumber = 4;

    /// <summary>Scalar paired with the null byte views.</summary>
    private const int NullNumber = 5;

    /// <summary>Text occupying the complete 12-byte inline area.</summary>
    private const string InlineText = "abcdefghijkl";

    /// <summary>Text one byte larger than the inline area.</summary>
    private const string ExternalText = "abcdefghijklm";

    /// <summary>Multibyte UTF-8 text larger than the inline area.</summary>
    private const string MultibyteText = "東京の景色と🌸";

    /// <summary>Binary data occupying the complete inline area.</summary>
    private static readonly byte[] InlineBinary = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 255];

    /// <summary>Binary data one byte larger than the inline area.</summary>
    private static readonly byte[] ExternalBinary = [255, 0, 128, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

    /// <summary>Checks byte views and a scalar in both IPC formats and every compression mode.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="compression">The IPC buffer compression mode.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false, ArrowIpcCompression.None)]
    [Arguments(false, ArrowIpcCompression.Lz4)]
    [Arguments(false, ArrowIpcCompression.Zstandard)]
    [Arguments(true, ArrowIpcCompression.None)]
    [Arguments(true, ArrowIpcCompression.Lz4)]
    [Arguments(true, ArrowIpcCompression.Zstandard)]
    public async Task RoundTripsByteViews(bool file, ArrowIpcCompression compression)
    {
        var schema = new Dictionary<string, ArrowNestedType>
        {
            [TextColumn] = ArrowNestedType.Utf8View(),
            [NumberColumn] = ArrowNestedType.Scalar(typeof(int)),
            [BinaryColumn] = ArrowNestedType.BinaryView(),
        };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [TextColumn] = InlineText, [NumberColumn] = 1, [BinaryColumn] = InlineBinary },
            new Dictionary<string, object?> { [TextColumn] = ExternalText, [NumberColumn] = ExternalNumber, [BinaryColumn] = ExternalBinary },
            new Dictionary<string, object?> { [TextColumn] = string.Empty, [NumberColumn] = EmptyNumber, [BinaryColumn] = Array.Empty<byte>() },
            new Dictionary<string, object?> { [TextColumn] = MultibyteText, [NumberColumn] = MultibyteNumber, [BinaryColumn] = ExternalBinary },
            new Dictionary<string, object?> { [TextColumn] = null, [NumberColumn] = NullNumber, [BinaryColumn] = null },
        ];

        await using var stream = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)RowCount);
        stream.Position = 0;
        var batches = await (file
            ? ArrowIpc.ReadFileBatchesAsync(stream, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None)).ToArrayAsync();

        await Assert.That(batches.Length).IsEqualTo(1);
        var batch = batches[0];
        await Assert.That(batch.Length).IsEqualTo(RowCount);
        await Assert.That(batch.Fields[TextIndex].IsView).IsTrue();
        await Assert.That(batch.Fields[NumberIndex].IsView).IsFalse();
        await Assert.That(batch.Fields[BinaryIndex].IsView).IsTrue();
        for (var row = 0; row < RowCount; row++)
        {
            await Assert.That(batch.GetValue(row, TextIndex)).IsEqualTo(rows[row][TextColumn]);
            await Assert.That(batch.GetValue(row, NumberIndex)).IsEqualTo(rows[row][NumberColumn]);
            var expectedBinary = (byte[]?)rows[row][BinaryColumn];
            var actualBinary = (byte[]?)batch.GetValue(row, BinaryIndex);
            if (expectedBinary is null)
            {
                await Assert.That(actualBinary).IsNull();
            }
            else
            {
                await Assert.That(actualBinary).IsNotNull();
                await Assert.That(actualBinary!.SequenceEqual(expectedBinary)).IsTrue();
            }
        }
    }
}
