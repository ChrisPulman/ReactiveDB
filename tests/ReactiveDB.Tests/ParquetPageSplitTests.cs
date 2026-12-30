// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks page and row group division with small bounds, so each case stays fast.</summary>
public sealed class ParquetPageSplitTests
{
    /// <summary>Bytes of a medium value.</summary>
    private const int ItemWidth = 100;

    /// <summary>Key shared by the encryption cases.</summary>
    private static readonly byte[] Key = "0123456789abcdef"u8.ToArray();

    /// <summary>Single text column.</summary>
    private static readonly ParquetField[] TextField = [ParquetField.Scalar(ParquetSplitFixture.Column, typeof(string))];

    /// <summary>Single list column.</summary>
    private static readonly ParquetField[] ListField = [ParquetField.List(ParquetSplitFixture.Column, ParquetField.Scalar(ParquetSplitFixture.Element, typeof(string)))];

    /// <summary>One list with three nulls.</summary>
    private static readonly object?[] Nulls = [null, null, null];

    /// <summary>Every codec keeps nested values and nulls when pages and row groups are divided.</summary>
    /// <param name="compression">Page codec.</param>
    /// <param name="dictionary">Whether repeated strings use a dictionary.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task DividesEveryCodec(
        [Matrix(
            ParquetCompression.Uncompressed,
            ParquetCompression.Snappy,
            ParquetCompression.Gzip,
            ParquetCompression.Brotli,
            ParquetCompression.Lz4Raw,
            ParquetCompression.Zstandard)]
        ParquetCompression compression,
        [Matrix(true, false)] bool dictionary)
    {
        var limits = ParquetSplitFixture.Small;
        var options = new ParquetWriteOptions { Compression = compression, DictionaryEncoding = dictionary, WritePageChecksums = true };
        var file = await ParquetSplitFixture.WriteAsync(ParquetSplitFixture.MixedFields(), ParquetSplitFixture.MixedRows(), options, limits);
        await Assert.That(string.Join('\n', await ParquetSplitFixture.TextAsync(file))).IsEqualTo(await MixedTextAsync());
        var chunks = await ParquetSplitFixture.ChunksAsync(file);
        await Assert.That(chunks[^1].RowGroupIndex).IsGreaterThan(1);
        var divided = new HashSet<int>();
        foreach (var chunk in chunks)
        {
            var (values, largest) = ParquetSplitFixture.Pages(file, chunk);
            var total = 0L;
            foreach (var count in values)
            {
                total += count;
            }

            await Assert.That(total).IsEqualTo(chunk.NumValues);
            await Assert.That(largest).IsLessThanOrEqualTo(limits.Page);
            if (values.Count > 1)
            {
                _ = divided.Add(chunk.ColumnId);
            }
        }

        await Assert.That(divided.Count).IsEqualTo(chunks[^1].ColumnId + 1);
    }

    /// <summary>Encrypted pages carry their own ordinals after division.</summary>
    /// <param name="algorithm">Page encryption.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetEncryptionAlgorithm.AesGcmV1)]
    [Arguments(ParquetEncryptionAlgorithm.AesGcmCtrV1)]
    public async Task DividesEncryptedPages(ParquetEncryptionAlgorithm algorithm)
    {
        var options = new ParquetWriteOptions { DictionaryEncoding = true, Encryption = new() { KeyResolver = static _ => Key, Algorithm = algorithm } };
        var file = await ParquetSplitFixture.WriteAsync(ParquetSplitFixture.MixedFields(), ParquetSplitFixture.MixedRows(), options, ParquetSplitFixture.Small);
        var credentials = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key, ExpectedFileSha256 = System.Security.Cryptography.SHA256.HashData(file) };
        await using var stream = new MemoryStream(file);
        var rows = await Parquet.ReadEncryptedAsync(stream, credentials, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join('\n', ParquetValueText.RenderAll(rows))).IsEqualTo(await MixedTextAsync());
    }

    /// <summary>Pages end between rows. Only a row above the split size continues on another page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ContinuesOnlyLongRows()
    {
        const int shortItems = 3;
        const int longItems = 40;
        const int rows = 20;
        var limits = ParquetSplitFixture.Small;
        var item = new string('v', ItemWidth);
        object?[] shortList = [item, item, item];
        var input = new object?[rows];
        Array.Fill(input, shortList);
        var shortRows = await ParquetSplitFixture.WriteAsync(ListField, ParquetSplitFixture.Rows(input), new(), limits);
        var (values, _) = ParquetSplitFixture.Pages(shortRows, (await ParquetSplitFixture.ChunksAsync(shortRows))[0]);
        await Assert.That(values.Count).IsEqualTo(rows);
        await Assert.That(values.TrueForAll(static count => count == shortItems)).IsTrue();
        var longList = new object?[longItems];
        Array.Fill(longList, item);
        var longRow = await ParquetSplitFixture.WriteAsync(ListField, ParquetSplitFixture.Rows(shortList, longList, null), new(), limits);
        (values, var largest) = ParquetSplitFixture.Pages(longRow, (await ParquetSplitFixture.ChunksAsync(longRow))[0]);
        await Assert.That(values.Count).IsGreaterThan(shortItems);
        await Assert.That(largest).IsLessThanOrEqualTo(limits.PageSplit);
        await Assert.That((await ParquetSplitFixture.TextAsync(longRow)).Length).IsEqualTo(shortItems);
    }

    /// <summary>A row above the group size gets its own group, and the rows around it keep their order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsolatesOversizedRow()
    {
        var wide = new string('w', ItemWidth);
        var rows = ParquetSplitFixture.Rows("a", null, wide, "b", null);
        var file = await ParquetSplitFixture.WriteAsync(TextField, rows, new(), ParquetSplitFixture.Small with { Group = ItemWidth });
        var counts = new List<long>();
        foreach (var chunk in await ParquetSplitFixture.ChunksAsync(file))
        {
            counts.Add(chunk.NumValues);
        }

        await Assert.That(string.Join(',', counts)).IsEqualTo("2,1,2");
        await Assert.That(string.Join(',', await ParquetSplitFixture.TextAsync(file))).IsEqualTo($"{{body:a}},{{body:null}},{{body:{wide}}},{{body:b}},{{body:null}}");
    }

    /// <summary>A dictionary above the split size falls back to plain pages.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeDictionaryUsesPlainPages()
    {
        const int distinct = 15;
        var values = new object?[distinct + distinct];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = new string((char)('a' + (index % distinct)), ItemWidth);
        }

        var rows = ParquetSplitFixture.Rows(values);
        var options = new ParquetWriteOptions { DictionaryEncoding = true };
        var plain = await ParquetSplitFixture.WriteAsync(TextField, rows, options, ParquetSplitFixture.Small);
        await Assert.That((await ParquetSplitFixture.ChunksAsync(plain))[0].DictionaryPageOffset).IsNull();
        var encoded = await ParquetSplitFixture.WriteAsync(TextField, rows, options, ParquetWriteLimits.Default);
        await Assert.That((await ParquetSplitFixture.ChunksAsync(encoded))[0].DictionaryPageOffset).IsNotNull();
        await Assert.That(string.Join(',', await ParquetSplitFixture.TextAsync(plain))).IsEqualTo(string.Join(',', await ParquetSplitFixture.TextAsync(encoded)));
    }

    /// <summary>A value fails when its page is too large before or after compression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsPageLimit()
    {
        const int overhead = 10;
        const string start = " has a value that needs a Parquet page of ";
        var limits = ParquetSplitFixture.Small;
        ParquetField[] nested = [ParquetField.List(ParquetSplitFixture.Column, ParquetField.Scalar(ParquetSplitFixture.Element, typeof(byte[])))];
        ParquetField[] flat = [ParquetField.Scalar(ParquetSplitFixture.Column, typeof(byte[]))];
        var exact = System.Security.Cryptography.RandomNumberGenerator.GetBytes(limits.Page - overhead);
        object?[] list = [exact];
        var plain = await Assert.ThrowsAsync<ArgumentException>(() => ParquetSplitFixture.WriteAsync(nested, ParquetSplitFixture.Rows([list]), new(), limits));
        await Assert.That(plain!.Message).StartsWith($"Column 'body.list.element'{start}");
        await Assert.That(plain.Message).Contains("The limit is 2048 bytes for a stored or decompressed page.");
        await Assert.That((await ParquetSplitFixture.WriteAsync(flat, ParquetSplitFixture.Rows(exact), new(), limits)).Length).IsGreaterThan(limits.Page);
        var snappy = new ParquetWriteOptions { Compression = ParquetCompression.Snappy };
        var compressed = await Assert.ThrowsAsync<ArgumentException>(() => ParquetSplitFixture.WriteAsync(flat, ParquetSplitFixture.Rows(exact), snappy, limits));
        await Assert.That(compressed!.Message).StartsWith($"Column 'body'{start}");
    }

    /// <summary>A row fails when one column needs more values or bytes than a chunk can hold.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsRowLimits()
    {
        const int most = 2;
        var limits = ParquetSplitFixture.Small;
        var values = await Assert.ThrowsAsync<ArgumentException>(() =>
            ParquetSplitFixture.WriteAsync(ListField, ParquetSplitFixture.Rows([Nulls]), new(), limits with { Values = most }));
        await Assert.That(values!.Message).StartsWith("Column 'body.list.element' has a row with 3 values. The limit is 2 values for one column of a row group.");
        object?[] items = [new string('c', limits.PageSplit), new string('d', limits.PageSplit)];
        var bytes = await Assert.ThrowsAsync<ArgumentException>(() =>
            ParquetSplitFixture.WriteAsync(ListField, ParquetSplitFixture.Rows([items]), new(), limits with { Chunk = limits.Page }));
        await Assert.That(bytes!.Message).Contains("The limit is 2048 bytes for one column of a row group.");
    }

    /// <summary>Metadata above the footer or row group limit fails during the export.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsMetadataLimits()
    {
        var options = new ParquetWriteOptions { RowGroupSize = 1 };
        var rows = ParquetSplitFixture.Rows("a", "b", "c");
        var smallFooter = ParquetSplitFixture.Small with { Footer = ItemWidth };
        foreach (var limits in new[] { smallFooter, ParquetSplitFixture.Small with { Groups = 1 } })
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => ParquetSplitFixture.WriteAsync(TextField, rows, options, limits));
            await Assert.That(error!.Message).StartsWith("The Parquet file needs too much metadata.");
        }

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ParquetSplitFixture.WriteAsync(ParquetSplitFixture.MixedFields(), [], options, smallFooter));
    }

    /// <summary>Schemas that the reader rejects fail before the first byte.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsSchemaLimits()
    {
        const int elements = 65_536;
        const int depth = 63;
        const int name = 1_048_577;
        var children = new ParquetField[elements];
        for (var index = 0; index < children.Length; index++)
        {
            children[index] = ParquetField.Scalar(index.ToString(CultureInfo.InvariantCulture), typeof(int));
        }

        var allowed = ParquetField.Scalar("x", typeof(int));
        for (var level = 1; level < depth; level++)
        {
            allowed = ParquetField.Struct("x", [allowed]);
        }

        foreach (var field in new[] { ParquetField.Struct("wide", children), ParquetField.Struct("x", [allowed]), ParquetField.Scalar(new('n', name), typeof(int)) })
        {
            await using var stream = new MemoryStream();
            var error = await Assert.ThrowsAsync<ArgumentException>(() =>
                Parquet.WriteFieldsAsync(AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(), [field], stream, new(), CancellationToken.None).AsTask());
            await Assert.That(error!.Message).Contains("limit");
            await Assert.That(stream.Length).IsEqualTo(0L);
        }

        var file = await ParquetSplitFixture.WriteAsync([allowed], [[]], new(), ParquetWriteLimits.Default);
        await Assert.That((await ParquetSplitFixture.TextAsync(file)).Length).IsEqualTo(1);
    }

    /// <summary>Reads the mixed rows from a file without divided pages.</summary>
    /// <returns>Expected text.</returns>
    private static async Task<string> MixedTextAsync()
    {
        var file = await ParquetSplitFixture.WriteAsync(ParquetSplitFixture.MixedFields(), ParquetSplitFixture.MixedRows(), new(), ParquetWriteLimits.Default);
        return string.Join('\n', await ParquetSplitFixture.TextAsync(file));
    }
}
