// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dictionary growth after an initially all-null record batch.</summary>
public sealed class ArrowDictionaryDeltaWriteTests
{
    /// <summary>Number of rows in a full writer batch.</summary>
    private const int BatchRows = 4096;

    /// <summary>Total rows across two full batches and one trailing row.</summary>
    private const int RowCount = (BatchRows * FullBatchCount) + 1;

    /// <summary>Number of full record batches before the trailing row.</summary>
    private const int FullBatchCount = 2;

    /// <summary>Index of the plain column in the schema.</summary>
    private const int PlainColumnIndex = 2;

    /// <summary>Number of variants alternating a value and null.</summary>
    private const int NullableVariants = 2;

    /// <summary>Number of record batches.</summary>
    private const int BatchCount = 3;

    /// <summary>Maximum dictionary cardinality.</summary>
    private const int DictionaryLimit = 128;

    /// <summary>Dictionary column that starts with nulls.</summary>
    private const string KeyColumn = "key";

    /// <summary>Dictionary column with stable values across batches.</summary>
    private const string OtherColumn = "other";

    /// <summary>Unencoded nullable column.</summary>
    private const string PlainColumn = "plain";

    /// <summary>Number of repeating key variants.</summary>
    private const int KeyVariants = 3;

    /// <summary>Checks first appearances, unchanged dictionaries, nulls and plain values.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="compression">Compression applied to record and dictionary batches.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, ArrowIpcCompression.None)]
    [Arguments(true, ArrowIpcCompression.None)]
    [Arguments(false, ArrowIpcCompression.Lz4)]
    [Arguments(true, ArrowIpcCompression.Lz4)]
    [Arguments(false, ArrowIpcCompression.Zstandard)]
    [Arguments(true, ArrowIpcCompression.Zstandard)]
    public async Task RoundTripsDictionaryGrowthAcrossThreeBatches(bool file, ArrowIpcCompression compression)
    {
        var expected = CreateRows();
        var schema = new Dictionary<string, Type> { [KeyColumn] = typeof(string), [OtherColumn] = typeof(string), [PlainColumn] = typeof(int) };
        var encoding = new ArrowDictionaryEncoding([KeyColumn, OtherColumn], DictionaryLimit, compression);
        await using var output = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteDictionaryFileAsync(expected.ToAsyncEnumerable(), schema, encoding, output, CancellationToken.None)
            : await ArrowIpc.WriteDictionaryStreamAsync(expected.ToAsyncEnumerable(), schema, encoding, output, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)RowCount);

        output.Position = 0;
        var batches = await (file
            ? ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(output, CancellationToken.None)).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(BatchCount);
        await Assert.That(batches[0].Length).IsEqualTo(BatchRows);
        await Assert.That(batches[1].Length).IsEqualTo(BatchRows);
        await Assert.That(batches[FullBatchCount].Length).IsEqualTo(1);
        for (var batchIndex = 0; batchIndex < batches.Length; batchIndex++)
        {
            await Assert.That(batches[batchIndex].Fields[0].DictionaryId).IsNotNull();
            await Assert.That(batches[batchIndex].Fields[1].DictionaryId).IsNotNull();
            await Assert.That(batches[batchIndex].Fields[PlainColumnIndex].DictionaryId).IsNull();
            for (var rowIndex = 0; rowIndex < batches[batchIndex].Length; rowIndex++)
            {
                var source = expected[(batchIndex * BatchRows) + rowIndex];
                await Assert.That(batches[batchIndex].GetValue(rowIndex, 0)).IsEqualTo(source[KeyColumn]);
                await Assert.That(batches[batchIndex].GetValue(rowIndex, 1)).IsEqualTo(source[OtherColumn]);
                await Assert.That(batches[batchIndex].GetValue(rowIndex, PlainColumnIndex)).IsEqualTo(source[PlainColumn]);
            }
        }

        output.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(output, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(output, CancellationToken.None)).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        await Assert.That(ParquetValueText.RenderAll(actual).AsSpan().SequenceEqual(ParquetValueText.RenderAll(expected))).IsTrue();
    }

    /// <summary>Creates null-only initial keys, later first appearances and a stable final batch.</summary>
    /// <returns>Rows spanning three record batches.</returns>
    private static IReadOnlyDictionary<string, object?>[] CreateRows()
    {
        var rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?>
            {
                [KeyColumn] = index < BatchRows ? null : (index % KeyVariants) switch { 0 => "first", 1 => "second", _ => null },
                [OtherColumn] = index % NullableVariants == 0 ? "stable" : null,
                [PlainColumn] = index % NullableVariants == 0 ? index : null,
            };
        }

        return rows;
    }
}
