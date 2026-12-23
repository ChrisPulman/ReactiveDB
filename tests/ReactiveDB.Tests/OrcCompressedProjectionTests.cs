// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed multi-stripe projection and batch windows with null-only streams.</summary>
public sealed class OrcCompressedProjectionTests
{
    /// <summary>Rows span two complete stripes and one partial stripe.</summary>
    private const int RowCount = 7;

    /// <summary>Rows per output stripe.</summary>
    private const int StripeRows = 3;

    /// <summary>Smallest supported compression block size.</summary>
    private const int BlockSize = 1_024;

    /// <summary>Unprojected text crosses a compression-block boundary.</summary>
    private const int TextLength = 2_048;

    /// <summary>Identifier field.</summary>
    private const string Id = "id";

    /// <summary>All-null projected field.</summary>
    private const string Empty = "empty";

    /// <summary>Projected field count.</summary>
    private const int FieldCount = 2;

    /// <summary>Checks projected rows and cross-stripe batch slices for every writer codec.</summary>
    /// <param name="compression">ORC compression codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcCompression.None)]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task ProjectedNullStreamsAndBatchWindows(OrcCompression compression)
    {
        await using var stream = new MemoryStream();
        OrcColumn[] columns = [new(Id, OrcColumnKind.Int), new(Empty, OrcColumnKind.Long), new("text", OrcColumnKind.String)];
        var options = new OrcWriteOptions { Compression = compression, BlockSize = BlockSize, StripeRows = StripeRows };
        await OrcFile.WriteAsync(stream, columns, Rows(), options, CancellationToken.None);
        stream.Position = 0;
        var projected = await OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = [Empty, Id] }, CancellationToken.None).ToArrayAsync();
        await Assert.That(projected.Length).IsEqualTo(RowCount);
        for (var index = 0; index < projected.Length; index++)
        {
            await Assert.That(projected[index].Count).IsEqualTo(FieldCount);
            await Assert.That(projected[index][Empty]).IsNull();
            await Assert.That(projected[index][Id]).IsEqualTo(index + 1);
        }

        stream.Position = 0;
        await CheckBatchesAsync(stream);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks a slice starting in one stripe and ending in the following stripe.</summary>
    /// <param name="stream">Compressed container rewound to its header.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckBatchesAsync(Stream stream)
    {
        const int offset = 2;
        const int limit = 4;
        var options = new OrcReadOptions { Columns = [Empty, Id], Offset = offset, Limit = limit };
        var count = 0;
        await foreach (var batch in OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None))
        {
            await Assert.That(batch.FieldNames.Count).IsEqualTo(FieldCount);
            await Assert.That(batch.FieldNames[0]).IsEqualTo(Empty);
            await Assert.That(batch.FieldNames[1]).IsEqualTo(Id);
            var nulls = batch.GetColumn(0);
            var ids = batch.GetColumn(1);
            await Assert.That(nulls.Length).IsEqualTo(batch.RowCount);
            for (var row = 0; row < batch.RowCount; row++)
            {
                await Assert.That(nulls.Span[row]).IsNull();
                await Assert.That(ids.Span[row]).IsEqualTo(offset + count + 1);
                count++;
            }
        }

        await Assert.That(count).IsEqualTo(limit);
    }

    /// <summary>Supplies nullable scalar rows with large unselected text values.</summary>
    /// <returns>Writer input rows.</returns>
    private static async IAsyncEnumerable<object?[]> Rows()
    {
        await Task.CompletedTask;
        var text = new string('x', TextLength);
        for (var id = 1; id <= RowCount; id++)
        {
            yield return [id, null, text];
        }
    }
}
