// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Writes Arrow IPC streams and files and reads them back through the readers.</summary>
public sealed class ArrowIpcWriteTests
{
    /// <summary>Rows that span two record batches.</summary>
    private const int ManyRows = 4097;

    /// <summary>Rows in the first batch of the independent fixtures.</summary>
    private const int FirstBatchRows = 3;

    /// <summary>Width of the footer length and trailing magic.</summary>
    private const int TrailerSize = 10;

    /// <summary>Width of the leading padded magic.</summary>
    private const int HeadSize = 8;

    /// <summary>Unsupported metadata version value.</summary>
    private const short OldVersion = 2;

    /// <summary>Metadata version V5.</summary>
    private const short VersionV5 = 4;

    /// <summary>Int type union value.</summary>
    private const byte IntType = 2;

    /// <summary>Rows in the exported query.</summary>
    private const long QueryRows = 2;

    /// <summary>Text column name.</summary>
    private const string Text = "text";

    /// <summary>Gets one column of every supported type.</summary>
    private static Dictionary<string, Type> AllTypes => new()
    {
        ["i8"] = typeof(sbyte), ["u8"] = typeof(byte), ["i16"] = typeof(short), ["u16"] = typeof(ushort), ["i32"] = typeof(int),
        ["u32"] = typeof(uint), ["i64"] = typeof(long), ["u64"] = typeof(ulong), ["f16"] = typeof(Half), ["f32"] = typeof(float),
        ["f64"] = typeof(double), ["flag"] = typeof(bool), [Text] = typeof(string),
    };

    /// <summary>Gets the schema of the independent primitive fixtures.</summary>
    private static Dictionary<string, Type> PrimitiveTypes => new()
    {
        ["i32"] = typeof(int), ["u64"] = typeof(ulong), ["i8"] = typeof(sbyte), ["i16"] = typeof(short), ["i64"] = typeof(long),
        ["u8"] = typeof(byte), ["u16"] = typeof(ushort), ["u32"] = typeof(uint), ["flag"] = typeof(bool), [Text] = typeof(string),
    };

    /// <summary>Round trips extremes, nulls, empty text and two batches through both formats.</summary>
    /// <param name="file">Whether to use the file format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsEveryType(bool file)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>
        {
            new Dictionary<string, object?>
            {
                ["i8"] = sbyte.MinValue, ["u8"] = byte.MaxValue, ["i16"] = short.MinValue, ["u16"] = ushort.MaxValue, ["i32"] = int.MinValue,
                ["u32"] = uint.MaxValue, ["i64"] = long.MinValue, ["u64"] = ulong.MaxValue, ["f16"] = Half.NegativeZero, ["f32"] = float.NaN,
                ["f64"] = double.NegativeInfinity, ["flag"] = false, [Text] = string.Empty,
            },
            new Dictionary<string, object?> { ["flag"] = true, [Text] = "東京😀" },
        };
        for (var row = rows.Count; row < ManyRows; row++)
        {
            rows.Add(new Dictionary<string, object?> { ["i32"] = row });
        }

        await using var output = new MemoryStream();
        await Assert.That(await WriteAsync(rows, AllTypes, output, file)).IsEqualTo((long)ManyRows);
        output.Position = 0;
        var actual = await ReadAsync(output, file);
        await Assert.That(actual.Count).IsEqualTo(ManyRows);
        await Assert.That(ParquetValueText.RenderAll(actual).AsSpan().SequenceEqual(ParquetValueText.RenderAll(Complete(rows)))).IsTrue();
        await Assert.That(BitConverter.HalfToUInt16Bits((Half)actual[0]["f16"]!)).IsEqualTo(BitConverter.HalfToUInt16Bits(Half.NegativeZero));
        await Assert.That(actual[1]["flag"] is true).IsTrue();
        await Assert.That(actual[1]["i8"]).IsNull();
    }

    /// <summary>Writes schema-only output for empty results in both formats.</summary>
    /// <param name="file">Whether to use the file format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesEmptyResults(bool file)
    {
        await using var output = new MemoryStream();
        await Assert.That(await WriteAsync([], AllTypes, output, file)).IsEqualTo(0L);
        output.Position = 0;
        await Assert.That((await ReadAsync(output, file)).Count).IsEqualTo(0);
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>Rewrites the independent primitive stream and reads the independent file fixture.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MatchesIndependentFixtures()
    {
        await using var source = new MemoryStream(await ArrowIpcTests.ReadFixtureAsync("primitives.arrows"));
        var expected = await ArrowIpcTests.ReadAllAsync(source, CancellationToken.None);
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), PrimitiveTypes, output, CancellationToken.None);
        output.Position = 0;
        await ArrowIpcTests.AssertExpectedAsync(await ArrowIpcTests.ReadAllAsync(output, CancellationToken.None));
        await using var independentFile = new MemoryStream(await ArrowIpcTests.ReadFixtureAsync("primitives.arrow"));
        var fileRows = await ArrowIpc.ReadFileAsync(independentFile, CancellationToken.None).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(fileRows).AsSpan().SequenceEqual(ParquetValueText.RenderAll(expected[..FirstBatchRows]))).IsTrue();
        independentFile.Position = 0;
        var first = await ArrowIpc.ReadFileAsync(independentFile, CancellationToken.None).FirstAsync();
        await Assert.That(first["i32"]).IsEqualTo(expected[0]["i32"]);
        independentFile.Position = 0;
        using var outer = new CancellationTokenSource();
        using var inner = new CancellationTokenSource();
        var linked = 0;
        await foreach (var row in ArrowIpc.ReadFileAsync(independentFile, outer.Token).WithCancellation(inner.Token))
        {
            linked += row.Count;
        }

        await Assert.That(linked).IsEqualTo(FirstBatchRows * PrimitiveTypes.Count);
    }

    /// <summary>Exports query results from a table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExportsQueryResults()
    {
        var database = new Database();
        const string script = "BEGIN; CREATE TABLE t (id INTEGER, label VARCHAR); INSERT INTO t VALUES (1, 'a'), (2, NULL); COMMIT;";
        _ = await database.ExecuteBatchAsync(script, CancellationToken.None);
        var rows = database.Current.QuerySql("SELECT id, label FROM t ORDER BY id", CancellationToken.None);
        await using var output = new MemoryStream();
        var schema = new Dictionary<string, Type> { ["id"] = typeof(int), ["label"] = typeof(string) };
        await Assert.That(await ArrowIpc.WriteFileAsync(rows, schema, output, CancellationToken.None)).IsEqualTo(QueryRows);
        output.Position = 0;
        var actual = await ArrowIpc.ReadFileAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(actual).AsSpan().SequenceEqual(["{id:1,label:a}", "{id:2,label:null}"])).IsTrue();
    }

    /// <summary>Rejects invalid arguments, schemas, rows and cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidWrites()
    {
        await using var output = new MemoryStream();
        var schema = new Dictionary<string, Type> { ["v"] = typeof(int) };
        var none = AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(null!, schema, output, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(none, null!, output, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(none, schema, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await using var readOnly = new MemoryStream([], false);
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(none, schema, readOnly, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(none, new Dictionary<string, Type>(), output, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(none, new Dictionary<string, Type> { [string.Empty] = typeof(int) }, output, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(none, new Dictionary<string, Type> { ["v"] = typeof(decimal) }, output, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
        await Assert.That(async () => await WriteAsync([new Dictionary<string, object?> { ["v"] = 1L }], schema, output, false)).Throws<ArgumentException>();
        await Assert.That(async () => await WriteAsync([null!], schema, output, false)).Throws<ArgumentNullException>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await ArrowIpc.WriteFileAsync(none, schema, output, canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects invalid lengths before consuming an unrelated block or the footer.</summary>
    /// <returns>Validation completion.</returns>
    [Test]
    public async Task RejectsInconsistentBlocks()
    {
        var schema = new Dictionary<string, Type> { ["v"] = typeof(int) };
        await using var output = new MemoryStream();
        _ = await WriteAsync([new Dictionary<string, object?> { ["v"] = 1 }], schema, output, true);
        var file = output.ToArray();
        var offset = HeadSize + HeadSize + BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(HeadSize + sizeof(int)));
        var metadata = HeadSize + BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(offset + sizeof(int)));
        var end = file.Length - TrailerSize - BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(file.Length - TrailerSize));
        var body = end - HeadSize - offset - metadata;
        await RejectFileAsync<FormatException>(WithFooter(file, Footer(ArrowFlatTableSchema(), new(1, [offset, metadata, -1]))));
        await RejectFileAsync<FormatException>(WithFooter(file, Footer(ArrowFlatTableSchema(), new(1, [offset, metadata, long.MaxValue]))));
        await RejectFileAsync<FormatException>(WithFooter(file, Footer(ArrowFlatTableSchema(), new(1, [offset, metadata - 1, body]))));
        await RejectFileAsync<FormatException>(WithFooter(file, Footer(ArrowFlatTableSchema(), new(1, [offset, metadata, body - 1]))));
        await RejectFileAsync<FormatException>(WithFooter(file, Footer(ArrowFlatTableSchema(), new(1, [end - HeadSize, HeadSize, 0]))));
        var dictionaries = Footer(ArrowFlatTableSchema(), new(0, []));
        dictionaries[2] = new ArrowFlatStructs(1, [offset, metadata, body]);
        await RejectFileAsync<FormatException>(WithFooter(file, dictionaries));
    }

    /// <summary>Rejects malformed file framing, footers and blocks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMalformedFiles()
    {
        var schema = new Dictionary<string, Type> { ["v"] = typeof(int) };
        await using var output = new MemoryStream();
        _ = await WriteAsync([new Dictionary<string, object?> { ["v"] = 1 }], schema, output, true);
        var valid = output.ToArray();
        await Assert.That(static () => ArrowIpc.ReadFileAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await using var unseekable = new System.IO.Compression.GZipStream(new MemoryStream(), System.IO.Compression.CompressionMode.Decompress);
        await Assert.That(() => ArrowIpc.ReadFileAsync(unseekable, CancellationToken.None)).Throws<ArgumentException>();
        await RejectFileAsync<FormatException>(valid[..TrailerSize]);
        await RejectFileAsync<FormatException>(Mutate(valid, 0, 0));
        await RejectFileAsync<FormatException>(Mutate(valid, valid.Length - 1, 0));
        await RejectFileAsync<FormatException>(Mutate(valid, valid.Length - TrailerSize + FirstBatchRows, (byte)sbyte.MaxValue));
        await RejectFileAsync<FormatException>(WithFooter(valid, Footer(ArrowFlatTableSchema(), new(1, [0, 0, 0]))));
        await RejectFileAsync<FormatException>(WithFooter(valid, Footer(ArrowFlatTableSchema(), new(1, [valid.Length, 0, 0]))));
        await RejectFileAsync<FormatException>(WithFooter(valid, Footer(ArrowFlatTableSchema(), new(1, [HeadSize, 0, 0]))));
        await RejectFileAsync<FormatException>(WithFooter(valid, new() { [0] = VersionV5 }));
        await RejectFileAsync<NotSupportedException>(WithFooter(valid, new() { [0] = OldVersion, [1] = ArrowFlatTableSchema() }));
        var dictionaries = Footer(ArrowFlatTableSchema(), new(0, []));
        dictionaries[2] = new ArrowFlatStructs(1, [HeadSize, 0, 0]);
        await RejectFileAsync<FormatException>(WithFooter(valid, dictionaries));
        var footerStart = valid.Length - TrailerSize - BinaryPrimitives.ReadInt32LittleEndian(valid.AsSpan(valid.Length - TrailerSize));
        await RejectFileAsync<FormatException>(WithFooter(valid, Footer(ArrowFlatTableSchema(), new(1, [footerStart - HeadSize, 0, 0]))));
        var batch = HeadSize + HeadSize + BinaryPrimitives.ReadInt32LittleEndian(valid.AsSpan(HeadSize + sizeof(int)));
        var crossing = WithFooter(valid, Footer(ArrowFlatTableSchema(), new(1, [batch, 0, 0])), footerStart - HeadSize - sizeof(int));
        await RejectFileAsync<FormatException>(crossing);
        await using var file = new MemoryStream(valid);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await ArrowIpc.ReadFileAsync(file, canceled.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Writes rows in the chosen format.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="schema">Schema.</param>
    /// <param name="output">Output stream.</param>
    /// <param name="file">Whether to use the file format.</param>
    /// <returns>Rows written.</returns>
    private static async Task<long> WriteAsync(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, Dictionary<string, Type> schema, Stream output, bool file) =>
        file
            ? await ArrowIpc.WriteFileAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);

    /// <summary>Reads rows in the chosen format.</summary>
    /// <param name="input">Input stream.</param>
    /// <param name="file">Whether to use the file format.</param>
    /// <returns>Rows.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(Stream input, bool file) =>
        file
            ? await ArrowIpc.ReadFileAsync(input, CancellationToken.None).ToArrayAsync()
            : await ArrowIpc.ReadStreamAsync(input, CancellationToken.None).ToArrayAsync();

    /// <summary>Adds explicit nulls for absent columns.</summary>
    /// <param name="rows">Sparse rows.</param>
    /// <returns>Complete rows in schema order.</returns>
    private static List<IReadOnlyDictionary<string, object?>> Complete(List<IReadOnlyDictionary<string, object?>> rows)
    {
        var result = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var row in rows)
        {
            var complete = new Dictionary<string, object?>();
            foreach (var column in AllTypes.Keys)
            {
                complete[column] = row.TryGetValue(column, out var value) ? value : null;
            }

            result.Add(complete);
        }

        return result;
    }

    /// <summary>Copies bytes with one byte changed.</summary>
    /// <param name="bytes">Original bytes.</param>
    /// <param name="index">Byte to change.</param>
    /// <param name="value">New value.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] Mutate(byte[] bytes, int index, byte value)
    {
        var copy = (byte[])bytes.Clone();
        copy[index] = value;
        return copy;
    }

    /// <summary>Creates a one-field schema table.</summary>
    /// <returns>The schema table.</returns>
    private static SortedDictionary<int, object> ArrowFlatTableSchema()
    {
        var type = new SortedDictionary<int, object> { [0] = sizeof(int) * HeadSize, [1] = true };
        var field = new SortedDictionary<int, object> { [0] = "v", [1] = true, [2] = IntType, [FirstBatchRows] = type };
        return new() { [1] = new[] { field } };
    }

    /// <summary>Creates a V5 footer table.</summary>
    /// <param name="schema">Schema table.</param>
    /// <param name="blocks">Record batch blocks.</param>
    /// <returns>The footer table.</returns>
    private static SortedDictionary<int, object> Footer(SortedDictionary<int, object> schema, ArrowFlatStructs blocks) =>
        new() { [0] = VersionV5, [1] = schema, [FirstBatchRows] = blocks };

    /// <summary>Replaces the footer of a valid file.</summary>
    /// <param name="valid">Valid file bytes.</param>
    /// <param name="footer">Replacement footer table.</param>
    /// <param name="end">Optional end of the retained bytes before the footer.</param>
    /// <returns>The new file bytes.</returns>
    private static byte[] WithFooter(byte[] valid, SortedDictionary<int, object> footer, int? end = null)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(valid.AsSpan(valid.Length - TrailerSize));
        var body = valid[..(end ?? (valid.Length - TrailerSize - length))];
        var metadata = ArrowFlatWriter.Build(footer);
        var trailer = new byte[TrailerSize];
        BinaryPrimitives.WriteInt32LittleEndian(trailer, metadata.Length);
        "ARROW1"u8.CopyTo(trailer.AsSpan(sizeof(int)));
        return [.. body, .. metadata, .. trailer];
    }

    /// <summary>Reads a file and expects an error.</summary>
    /// <typeparam name="T">Expected exception type.</typeparam>
    /// <param name="bytes">File bytes.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectFileAsync<T>(byte[] bytes)
        where T : Exception
    {
        await using var input = new MemoryStream(bytes);
        await Assert.That(async () => await ArrowIpc.ReadFileAsync(input, CancellationToken.None).ToArrayAsync()).Throws<T>();
    }
}
