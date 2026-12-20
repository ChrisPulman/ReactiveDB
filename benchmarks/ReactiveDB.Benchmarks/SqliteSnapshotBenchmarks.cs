// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures header validation and streaming a 100-row SQLite table without file I/O.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Rows = 100")]
public class SqliteSnapshotBenchmarks
{
    /// <summary>Benchmark table name.</summary>
    private const string SampleName = "sample";

    /// <summary>Fixture format constant CellArrayStart.</summary>
    private const int CellArrayStart = 8;

    /// <summary>Fixture format constant CellContentField.</summary>
    private const int CellContentField = 5;

    /// <summary>Fixture format constant CellCountField.</summary>
    private const int CellCountField = 3;

    /// <summary>Fixture format constant CellPrefixBytes.</summary>
    private const int CellPrefixBytes = 2;

    /// <summary>Fixture format constant EncodingField.</summary>
    private const int EncodingField = 56;

    /// <summary>Fixture format constant FixturePageCount.</summary>
    private const int FixturePageCount = 2;

    /// <summary>Fixture format constant HeaderBytes.</summary>
    private const int HeaderBytes = 100;

    /// <summary>Fixture format constant LatestFormat.</summary>
    private const int LatestFormat = 4;

    /// <summary>Fixture format constant LeafFractionField.</summary>
    private const int LeafFractionField = 23;

    /// <summary>Fixture format constant MaximumFractionField.</summary>
    private const int MaximumFractionField = 21;

    /// <summary>Fixture format constant MaximumFractionValue.</summary>
    private const int MaximumFractionValue = 64;

    /// <summary>Fixture format constant MinimumFractionField.</summary>
    private const int MinimumFractionField = 22;

    /// <summary>Fixture format constant MinimumFractionValue.</summary>
    private const int MinimumFractionValue = 32;

    /// <summary>Fixture format constant PageBytes.</summary>
    private const int PageBytes = 4_096;

    /// <summary>Fixture format constant PageCountField.</summary>
    private const int PageCountField = 28;

    /// <summary>Fixture format constant PageSizeField.</summary>
    private const int PageSizeField = 16;

    /// <summary>Fixture format constant ReadVersionField.</summary>
    private const int ReadVersionField = 19;

    /// <summary>Fixture format constant RowCount.</summary>
    private const int RowCount = 100;

    /// <summary>Fixture format constant SchemaFormatField.</summary>
    private const int SchemaFormatField = 44;

    /// <summary>Fixture format constant TableLeafKind.</summary>
    private const int TableLeafKind = 13;

    /// <summary>Fixture format constant TextSerialBase.</summary>
    private const int TextSerialBase = 13;

    /// <summary>Fixture format constant WriteVersionField.</summary>
    private const int WriteVersionField = 18;

    /// <summary>Two-page fixture storage.</summary>
    private byte[] _bytes = [];

    /// <summary>Creates an ordinary two-page SQLite-format rowid table.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _bytes = new byte[PageBytes * FixturePageCount];
        "SQLite format 3\0"u8.CopyTo(_bytes);
        BinaryPrimitives.WriteUInt16BigEndian(_bytes.AsSpan(PageSizeField), PageBytes);
        _bytes[WriteVersionField] = 1;
        _bytes[ReadVersionField] = 1;
        _bytes[MaximumFractionField] = MaximumFractionValue;
        _bytes[MinimumFractionField] = MinimumFractionValue;
        _bytes[LeafFractionField] = MinimumFractionValue;
        BinaryPrimitives.WriteUInt32BigEndian(_bytes.AsSpan(PageCountField), FixturePageCount);
        BinaryPrimitives.WriteUInt32BigEndian(_bytes.AsSpan(SchemaFormatField), LatestFormat);
        BinaryPrimitives.WriteUInt32BigEndian(_bytes.AsSpan(EncodingField), 1);
        var schema = Record("table", SampleName, SampleName, (long)FixturePageCount, "CREATE TABLE sample(v TEXT)");
        WriteLeaf(0, HeaderBytes, [schema]);
        var rows = new byte[RowCount][];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = Record("snapshot payload");
        }

        WriteLeaf(PageBytes, 0, rows);
    }

    /// <summary>Opens and validates a snapshot header.</summary>
    /// <returns>Page count.</returns>
    [Benchmark]
    public async Task<uint> Open()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return reader.PageCount;
    }

    /// <summary>Streams 100 rows, including schema lookup.</summary>
    /// <returns>Number of rows read.</returns>
    [Benchmark]
    public async Task<int> ReadRows()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var reader = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var count = 0;
        await foreach (var row in reader.ReadTableAsync(SampleName, CancellationToken.None))
        {
            count += row.Values.Count;
        }

        return count;
    }

    /// <summary>Encodes small ASCII or integer values as a physical record.</summary>
    /// <param name="values">Field values.</param>
    /// <returns>Record bytes.</returns>
    private static byte[] Record(params object[] values)
    {
        using var result = new MemoryStream();
        result.WriteByte((byte)(values.Length + 1));
        foreach (var value in values)
        {
            result.WriteByte(value is long ? (byte)1 : (byte)(TextSerialBase + (Encoding.UTF8.GetByteCount((string)value) * sizeof(short))));
        }

        foreach (var value in values)
        {
            if (value is long integer)
            {
                result.WriteByte((byte)integer);
            }
            else
            {
                result.Write(Encoding.UTF8.GetBytes((string)value));
            }
        }

        return result.ToArray();
    }

    /// <summary>Writes a leaf page containing short records.</summary>
    /// <param name="pageStart">Page base offset.</param>
    /// <param name="header">Page header offset.</param>
    /// <param name="records">Record payloads.</param>
    private void WriteLeaf(int pageStart, int header, byte[][] records)
    {
        _bytes[pageStart + header] = TableLeafKind;
        BinaryPrimitives.WriteUInt16BigEndian(_bytes.AsSpan(pageStart + header + CellCountField), (ushort)records.Length);
        var cursor = PageBytes;
        for (var i = 0; i < records.Length; i++)
        {
            var record = records[i];
            cursor -= record.Length + CellPrefixBytes;
            _bytes[pageStart + cursor] = (byte)record.Length;
            _bytes[pageStart + cursor + 1] = (byte)(i + 1);
            record.CopyTo(_bytes, pageStart + cursor + CellPrefixBytes);
            BinaryPrimitives.WriteUInt16BigEndian(_bytes.AsSpan(pageStart + header + CellArrayStart + (i * sizeof(short))), (ushort)cursor);
        }

        BinaryPrimitives.WriteUInt16BigEndian(_bytes.AsSpan(pageStart + header + CellContentField), (ushort)cursor);
    }
}
