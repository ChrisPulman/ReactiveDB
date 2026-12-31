// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Writes and inspects Parquet files with small size bounds.</summary>
internal static class ParquetSplitFixture
{
    /// <summary>Column name of the single-column cases.</summary>
    internal const string Column = "body";

    /// <summary>Element name of lists.</summary>
    internal const string Element = "element";

    /// <summary>Required column of the mixed schema.</summary>
    private const string Id = "id";

    /// <summary>Rows in the mixed schema.</summary>
    private const int RowCount = 300;

    /// <summary>Digits of the widest decimal.</summary>
    private const int Precision = 38;

    /// <summary>Characters of the longest text.</summary>
    private const int Width = 40;

    /// <summary>Small page target.</summary>
    private const int Target = 256;

    /// <summary>Small page split size.</summary>
    private const int Split = 1024;

    /// <summary>Small row group size.</summary>
    private const int Group = 16_384;

    /// <summary>Lists with no items, only null, and mixed items.</summary>
    private static readonly object?[][] Tags = [[], [null], [new string('t', Width), null, "\u00e9"]];

    /// <summary>Binary lists of map values.</summary>
    private static readonly object?[][] Blobs = [[], [null], ["blob"u8.ToArray(), null, Array.Empty<byte>()]];

    /// <summary>Gets small bounds in the same proportions as the defaults.</summary>
    internal static ParquetWriteLimits Small { get; } = new() { PageTarget = Target, PageSplit = Split, Page = Split + Split, Group = Group };

    /// <summary>Writes a file with explicit bounds.</summary>
    /// <param name="fields">Schema.</param>
    /// <param name="rows">Input rows.</param>
    /// <param name="options">Writer options.</param>
    /// <param name="limits">Size bounds.</param>
    /// <returns>File content.</returns>
    internal static async Task<byte[]> WriteAsync(ParquetField[] fields, IEnumerable<Dictionary<string, object?>> rows, ParquetWriteOptions options, ParquetWriteLimits limits)
    {
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, options, limits, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Reads every row as text.</summary>
    /// <param name="file">File content.</param>
    /// <returns>One line per row.</returns>
    internal static async Task<string[]> TextAsync(byte[] file)
    {
        await using var stream = new MemoryStream(file);
        return ParquetValueText.RenderAll(await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync());
    }

    /// <summary>Reads the chunk metadata.</summary>
    /// <param name="file">File content.</param>
    /// <returns>Chunks in file order.</returns>
    internal static async Task<IReadOnlyList<ParquetColumnMetadata>> ChunksAsync(byte[] file)
    {
        await using var stream = new MemoryStream(file);
        return await Parquet.ReadColumnMetadataAsync(stream, CancellationToken.None);
    }

    /// <summary>Reads the data page headers of one chunk.</summary>
    /// <param name="file">File content.</param>
    /// <param name="chunk">Chunk metadata.</param>
    /// <returns>Values in each data page and the largest raw or stored page.</returns>
    internal static (List<int> Values, int Largest) Pages(byte[] file, ParquetColumnMetadata chunk)
    {
        const int rawField = 2;
        const int storedField = 3;
        const int dataField = 5;
        var values = new List<int>();
        var largest = 0;
        var offset = (int)(chunk.DictionaryPageOffset ?? chunk.DataPageOffset);
        var end = offset + (int)chunk.CompressedSize;
        while (offset < end)
        {
            var header = ParquetCompact.Read(file, ref offset);
            var stored = (int)header[storedField];
            largest = Math.Max(largest, Math.Max((int)header[rawField], stored));
            if (header.TryGetValue(dataField, out var data))
            {
                values.Add((int)((Dictionary<int, object>)data)[1]);
            }

            offset += stored;
        }

        return (values, largest);
    }

    /// <summary>Creates single-column rows.</summary>
    /// <param name="values">Column values.</param>
    /// <returns>Input rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Dictionary<string, object?>[] Rows(params object?[] values) =>
        Array.ConvertAll(values, static value => new Dictionary<string, object?> { [Column] = value });

    /// <summary>Creates a schema with every physical type and each nested kind.</summary>
    /// <returns>Top-level fields.</returns>
    internal static ParquetField[] MixedFields() =>
    [
        ParquetField.Scalar(Id, typeof(int)).AsRequired(),
        ParquetField.Scalar("flag", typeof(bool)),
        ParquetField.Scalar("big", typeof(long)),
        ParquetField.Scalar("single", typeof(float)),
        ParquetField.Scalar("number", typeof(double)),
        ParquetField.Scalar("uuid", typeof(Guid)),
        ParquetField.Scalar("text", typeof(string)),
        ParquetField.Decimal("amount", Precision, 1),
        ParquetField.List("tags", ParquetField.Scalar(Element, typeof(string))),
        ParquetField.Map("map", ParquetField.Scalar("key", typeof(int)), ParquetField.List("value", ParquetField.Scalar(Element, typeof(byte[])))),
        ParquetField.Struct("group", [ParquetField.Scalar("name", typeof(string)), ParquetField.Scalar("count", typeof(int))]),
    ];

    /// <summary>Creates rows in which each optional column is null in turn.</summary>
    /// <returns>Input rows.</returns>
    internal static Dictionary<string, object?>[] MixedRows()
    {
        const int letters = 5;
        const float half = 0.5F;
        const decimal tenth = 0.1M;
        var fields = MixedFields();
        var rows = new Dictionary<string, object?>[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            var text = new string((char)('a' + (index % letters)), Width);
            rows[index] = new()
            {
                ["flag"] = int.IsEvenInteger(index),
                ["big"] = (long)index << Width,
                ["single"] = index * half,
                ["number"] = (double)index * half,
                ["uuid"] = new Guid(index, 0, 0, new byte[sizeof(long)]),
                ["text"] = text,
                ["amount"] = index * tenth,
                ["tags"] = Tags[index % Tags.Length],
                ["map"] = new Dictionary<int, object?> { [index] = Blobs[index % Blobs.Length], [-1] = null },
                ["group"] = new Dictionary<string, object?> { ["name"] = text, ["count"] = null },
                [fields[index % fields.Length].Name] = null,
                [Id] = index,
            };
        }

        return rows;
    }
}
