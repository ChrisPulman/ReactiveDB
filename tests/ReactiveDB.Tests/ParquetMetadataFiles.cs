// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Creates Parquet files for tests of the metadata functions.</summary>
internal static class ParquetMetadataFiles
{
    /// <summary>First byte after the leading magic, where pages start.</summary>
    internal const int PageStart = 4;

    /// <summary>Length field and trailing magic.</summary>
    private const int TrailerBytes = 8;

    /// <summary>Writes two row groups with statistics, a null and repeated metadata keys.</summary>
    /// <param name="path">Output file.</param>
    /// <param name="first">First identifier.</param>
    /// <returns>File content.</returns>
    internal static async Task<byte[]> WriteAsync(string path, int first)
    {
        const int groupSize = 2;
        ParquetField[] fields = [ParquetField.Scalar("id", typeof(int)), ParquetField.Scalar("reading", typeof(double)), ParquetField.List("tags", ParquetField.Scalar("element", typeof(string)))];
        IReadOnlyDictionary<string, object?>[] rows = [Row(first), Row(null), Row(first + 1)];
        var options = new ParquetWriteOptions
        {
            RowGroupSize = groupSize,
            Compression = ParquetCompression.Snappy,
            KeyValueMetadata = [new("k", [0, byte.MaxValue]), new("k", null), new("a", []), new("k", [1])],
        };
        await using (var stream = File.Create(path))
        {
            _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, options, CancellationToken.None);
        }

        return await File.ReadAllBytesAsync(path);
    }

    /// <summary>Finds the first byte of the footer.</summary>
    /// <param name="content">File content.</param>
    /// <returns>Footer position, which is also the end of all pages.</returns>
    internal static int FooterStart(byte[] content) =>
        content.Length - TrailerBytes - BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(content.Length - TrailerBytes));

    /// <summary>Overwrites every page byte and keeps the footer.</summary>
    /// <param name="content">File content.</param>
    /// <returns>Content with unreadable pages.</returns>
    internal static byte[] CorruptPages(byte[] content)
    {
        var result = (byte[])content.Clone();
        result.AsSpan(PageStart..FooterStart(content)).Fill(byte.MaxValue);
        return result;
    }

    /// <summary>Runs a file query and formats its rows with value types.</summary>
    /// <param name="database">Granted database.</param>
    /// <param name="sql">Query.</param>
    /// <returns>One line per row.</returns>
    internal static async Task<string[]> LinesAsync(Database database, string sql)
    {
        var rows = await database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        return Array.ConvertAll(rows, static row => Join(row.Values, ';'));
    }

    /// <summary>Formats the values of a row.</summary>
    /// <param name="values">Values in column order.</param>
    /// <param name="separator">Text between values.</param>
    /// <returns>One line.</returns>
    private static string Join(IEnumerable<object?> values, char separator)
    {
        var parts = new List<string>();
        foreach (var value in values)
        {
            parts.Add(Describe(value));
        }

        return string.Join(separator, parts);
    }

    /// <summary>Formats one value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Text that differs for null, text, numbers and bytes.</returns>
    private static string Describe(object? value) => value switch
    {
        null => "null",
        string text => $"'{text}'",
        Blob blob => $"x{Convert.ToHexString(blob.Bytes)}",
        System.Collections.Immutable.ImmutableArray<object?> items => $"[{string.Join(',', items)}]",
        _ => string.Create(CultureInfo.InvariantCulture, $"{value}"),
    };

    /// <summary>Creates one row.</summary>
    /// <param name="id">Optional identifier.</param>
    /// <returns>Input row.</returns>
    private static Dictionary<string, object?> Row(int? id)
    {
        const double reading = 1.5;
        return new() { ["id"] = id, ["reading"] = reading, ["tags"] = new object?[] { "x" } };
    }
}
