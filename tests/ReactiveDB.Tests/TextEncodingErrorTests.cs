// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks that text that is not Unicode raises the format error of its reader with a position and without a path.</summary>
public sealed class TextEncodingErrorTests
{
    /// <summary>Input file.</summary>
    private const string Name = "input.txt";

    /// <summary>Bytes before the invalid one when it lies behind the first block of the readers.</summary>
    private const int Far = 10_000;

    /// <summary>Size limit of one JSON value.</summary>
    private const int Limit = 1 << 20;

    /// <summary>Rows that automatic readers sample.</summary>
    private const int Sample = 2;

    /// <summary>JSON value with a lone surrogate behind a character of two bytes.</summary>
    private const string Lone = """{"a":"é\ud800x"}""";

    /// <summary>Position of the escape in <see cref="Lone"/>.</summary>
    private const string LonePosition = "(byte offset 8)";

    /// <summary>Creates the table that receives the rows.</summary>
    private const string OneColumn = "CREATE TABLE target (a VARCHAR)";

    /// <summary>Marks an invalid byte in the text of a case.</summary>
    private const char Invalid = '!';

    /// <summary>Every JSON file reader names the position of the escape.</summary>
    /// <param name="sql">Statement that reads the file.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT * FROM read_json('input.txt')")]
    [Arguments("SELECT * FROM read_json_auto('input.txt')")]
    [Arguments("SELECT * FROM read_ndjson('input.txt')")]
    [Arguments("SELECT * FROM read_json_objects('input.txt')")]
    [Arguments("SELECT * FROM read_ndjson_objects('input.txt')")]
    [Arguments("COPY target FROM 'input.txt' (FORMAT json)")]
    public async Task JsonFilesNameLoneSurrogates(string sql)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Name), Lone);
        _ = await root.ExecuteAsync(OneColumn);
        var error = await Assert.That(async () => await RunAsync(root, sql)).Throws<JsonException>();
        await Assert.That(error!.Message).Contains(LonePosition);
        await AssertNoPathAsync(root, error);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(root.Database.Current, "SELECT count(*) AS n FROM target")).IsEqualTo("0");
    }

    /// <summary>Names, values and nested strings are checked, and valid pairs and escaped backslashes are kept.</summary>
    /// <param name="json">Values.</param>
    /// <param name="offset">Position of the invalid escape, or minus one.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("""{"\ud800":1}""", 2)]
    [Arguments("""{"a":["\uDC00"]}""", 7)]
    [Arguments("""{"a":"\udc00\ud800"}""", 6)]
    [Arguments("""{"a":"\ud800\ud800"}""", 6)]
    [Arguments("""{"a":"\ud83d\ude00\ud83d"}""", 18)]
    [Arguments("""{"a":"\ud83d\n"}""", 6)]
    [Arguments("""{"a":"\ud83d\u0041"}""", 6)]
    [Arguments("""{"a":"\\ud800\n\u00e9\ud83d\ude00"}""", -1)]
    [Arguments("""[{"a":1},{"a":"\ud800"}]""", 15)]
    [Arguments("{\"a\":1}\r\n{\"a\":\"\\ud800\"}", 15)]
    [Arguments("\uFEFF{\"a\":\"\\ud800\"}", 9)]
    public async Task EveryJsonStringIsChecked(string json, int offset)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        foreach (var size in new[] { 1, Sample, bytes.Length })
        {
            await using var stream = new ChunkedStream(bytes, size);
            var read = async () => await MalformedInputHarness.DrainAsync(stream.QueryJsonObjectsAsync(Limit, "SELECT * FROM read_json_objects('input')", CancellationToken.None));
            if (offset < 0)
            {
                await Assert.That(await read()).IsEqualTo(1);
                continue;
            }

            var error = await Assert.That(read).Throws<JsonException>();
            await Assert.That(error!.Message).Contains($"(byte offset {offset.ToString(CultureInfo.InvariantCulture)})");
        }
    }

    /// <summary>Invalid UTF-8 in JSON is named by its position too.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidJsonBytesAreNamed()
    {
        await using var stream = new MemoryStream(Bytes("""{"a":1} {"a":"é!"}"""));
        var error = await Assert.That(async () => await MalformedInputHarness.DrainAsync(stream.QueryJsonAutoAsync(Sample, Limit, "SELECT * FROM read_json_auto('input')", CancellationToken.None)))
            .Throws<JsonException>();
        await Assert.That(error!.Message).Contains("(byte offset 16)");
    }

    /// <summary>Typed JSON lines and table snapshots use the JSON error with the position in the line.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypedReadersUseTheJsonError()
    {
        await using var lines = new MemoryStream("\"\\ud800\"\n"u8.ToArray());
        var read = async () => await MalformedInputHarness.DrainAsync(JsonLines.ReadAsync(lines, EncodingJsonContext.Default.String, Limit, CancellationToken.None));
        _ = await Assert.That(read).Throws<JsonException>();
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Name), """["\ud800"]""");
        var load = async () => await TableStorage.LoadAsync(root.Combine(Name), static value => value, EncodingJsonContext.Default.StringArray, CancellationToken.None);
        _ = await Assert.That(load).Throws<JsonException>();
    }

    /// <summary>SQL functions that read a document name the character, and functions that only check the syntax accept it.</summary>
    /// <param name="expression">Expression, in which D stands for the document.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_extract(D, '$.a')")]
    [Arguments("json_extract_string(D, '$.a')")]
    [Arguments("json_value(D, '$.a')")]
    [Arguments("json_keys(D)")]
    [Arguments("json_structure(D)")]
    [Arguments("json_transform(D, '{\"a\":\"VARCHAR\"}')")]
    [Arguments("json_contains(D, '\"a\"')")]
    [Arguments("json_contains('{}', D)")]
    [Arguments("json_merge_patch(D, '{\"b\":1}')")]
    [Arguments("json_merge_patch('{\"b\":1}', D)")]
    [Arguments("json_deep_merge(D, D)")]
    [Arguments("json_set(D, '$.b', '1')")]
    [Arguments("json_strip_nulls(D)")]
    [Arguments("json_pretty(D)")]
    [Arguments("json(D)")]
    [Arguments("(D)::JSON::VARIANT")]
    public async Task SqlFunctionsUseTheFormatError(string expression)
    {
        var sql = expression.Replace("D", "'{\"é\":\"\\ud800\"}'", StringComparison.Ordinal);
        var error = await Assert.That(async () => await SqlCatalogTestHelpers.ReadAsync(new Database().Current, $"SELECT {sql} AS v")).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Invalid Unicode surrogate escape in a JSON string (character 7).");
    }

    /// <summary>The syntax of an escape is valid, and text that is no UTF-16 raises the format error.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SyntaxIsNotUnicode()
    {
        var snapshot = new Database().Current;
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, """SELECT json_valid('"\ud800"') AS v""")).IsEqualTo("True");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, """SELECT json_extract_string('["\ud83d\ude00"]', '$[0]') AS v""")).IsEqualTo("😀");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, """SELECT json_valid('"\ud800') AS v""")).IsEqualTo("False");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(snapshot, "SELECT json_valid('\"\ud800\"') AS v")).IsEqualTo("False");
        _ = await Assert.That(async () => await SqlCatalogTestHelpers.ReadAsync(snapshot, "SELECT json_extract('[\"\ud800\"]', '$[0]') AS v")).Throws<FormatException>();
        _ = await Assert.That(async () => await SqlCatalogTestHelpers.ReadAsync(snapshot, "SELECT json_merge_patch('[\"\ud800\"]', '{}') AS v")).Throws<FormatException>();
        _ = await Assert.That(async () => await SqlCatalogTestHelpers.ReadAsync(snapshot, """SELECT json_extract('["\ud800"', '$[0]') AS v""")).Throws<FormatException>();
        _ = await Assert.That(async () => await SqlCatalogTestHelpers.ReadAsync(snapshot, """SELECT json_extract('{}', '$."\ud800"') AS v""")).Throws<FormatException>();
    }

    /// <summary>Every CSV file reader names the byte, the record and the field.</summary>
    /// <param name="sql">Statement that reads the file.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT * FROM read_csv('input.txt')")]
    [Arguments("SELECT * FROM read_csv_auto('input.txt')")]
    [Arguments("SELECT * FROM read_csv('input.txt', header=true, columns={'a': 'VARCHAR', 'b': 'VARCHAR'})")]
    [Arguments("SELECT * FROM read_csv('input.txt', header=true, all_varchar=true)")]
    [Arguments("COPY target FROM 'input.txt' (FORMAT csv, HEADER)")]
    public async Task CsvFilesNameInvalidBytes(string sql)
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine(Name), Bytes("a,b\né,x!y\n"));
        _ = await root.ExecuteAsync("CREATE TABLE target (a VARCHAR, b VARCHAR)");
        var error = await Assert.That(async () => await RunAsync(root, sql)).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Invalid UTF-8 (byte offset 8) at CSV record 2, field 2.");
        await AssertNoPathAsync(root, error);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(root.Database.Current, "SELECT count(*) AS n FROM target")).IsEqualTo("0");
    }

    /// <summary>The position is right behind the sample, behind byte order marks and at the end of the input.</summary>
    /// <param name="start">Text before the filling.</param>
    /// <param name="end">Text after the filling.</param>
    /// <param name="distance">Bytes from the end of the filling to the invalid byte.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a\n", "!\n", 0)]
    [Arguments("\uFEFFa\n", "é!", 2)]
    [Arguments("a\n", "é?", 2)]
    [Arguments("a\n", "\nend\n\"!\"\n", 6)]
    public async Task CsvPositionsAreExact(string start, string end, int distance)
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine(Name), Bytes(start + new string('x', Far) + end));
        var offset = Encoding.UTF8.GetByteCount(start) + Far + distance;
        foreach (var sql in new[] { "SELECT * FROM read_csv('input.txt', header=true, columns={'a': 'VARCHAR'})", "SELECT * FROM read_csv_auto('input.txt')" })
        {
            var error = await Assert.That(async () => await RunAsync(root, sql)).Throws<FormatException>();
            await Assert.That(error!.Message).Contains($"Invalid UTF-8 (byte offset {offset.ToString(CultureInfo.InvariantCulture)}) at CSV record");
        }
    }

    /// <summary>Compressed text is not repaired silently either.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CompressedTextIsChecked()
    {
        using var root = new TransferRoot();
        await using var packed = new MemoryStream();
        await using (var gzip = new GZipStream(packed, CompressionMode.Compress, true))
        {
            await gzip.WriteAsync(Bytes("a\nx!\n"));
        }

        packed.Position = 0;
        const string sql = "SELECT * FROM read_csv_auto('input')";
        var read = async () => await MalformedInputHarness.DrainAsync(packed.QueryCsvAutoAsync(QueryCompression.GZip, Limit, sql, CancellationToken.None));
        var error = await Assert.That(read).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("(byte offset 3) at CSV record 2, field 1.");
        await File.WriteAllBytesAsync(root.Combine("input.csv.gz"), packed.ToArray());
        _ = await root.ExecuteAsync(OneColumn);
        error = await Assert.That(async () => await RunAsync(root, "COPY target FROM 'input.csv.gz' (FORMAT csv, HEADER)")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("(byte offset 3) at CSV record 2, field 1.");
    }

    /// <summary>A caller's own strict reader raises the same error, and a table import still detects other encodings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OwnReadersAndOtherEncodingsWork()
    {
        await using var stream = new MemoryStream(Bytes("a\nx!\n"));
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        var error = await Assert.That(async () => await MalformedInputHarness.DrainAsync(Csv.ReadAsync(reader, CancellationToken.None))).Throws<FormatException>();
        await Assert.That(error!.InnerException).IsTypeOf<DecoderFallbackException>();
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(OneColumn);
        var count = 0;
        foreach (var encoding in new[] { Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32, new UTF32Encoding(true, true), Encoding.UTF8 })
        {
            await File.WriteAllTextAsync(root.Combine(Name), $"a\né😀{new string('x', Far)}\n", encoding);
            _ = await root.ExecuteAsync("COPY target FROM 'input.txt' (FORMAT csv, HEADER)");
            count++;
        }

        var expected = $"SELECT count(*) AS n FROM target WHERE a = 'é😀' || repeat('x', {Far.ToString(CultureInfo.InvariantCulture)})";
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(root.Database.Current, expected)).IsEqualTo(count.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Encodes text and replaces the markers with bytes that UTF-8 never has at their place.</summary>
    /// <param name="text">Text, in which ! is an invalid byte and ? an incomplete character.</param>
    /// <returns>Input.</returns>
    private static byte[] Bytes(string text)
    {
        const byte never = 0xFF;
        const byte lead = 0xC3;
        var bytes = Encoding.UTF8.GetBytes(text);
        bytes.AsSpan().Replace((byte)Invalid, never);
        bytes.AsSpan().Replace((byte)'?', lead);
        return bytes;
    }

    /// <summary>Runs a query with file readers or a COPY statement.</summary>
    /// <param name="root">Files and database.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>Rows.</returns>
    private static async Task<long> RunAsync(TransferRoot root, string sql) => sql.StartsWith("COPY", StringComparison.Ordinal)
        ? await root.ExecuteAsync(sql)
        : await MalformedInputHarness.DrainAsync(root.Database.Current.QueryFilesSqlAsync(sql, root.Path, CancellationToken.None));

    /// <summary>Checks that an error does not reveal where the file is.</summary>
    /// <param name="root">Files.</param>
    /// <param name="error">Error of a reader.</param>
    /// <returns>Completion.</returns>
    private static async Task AssertNoPathAsync(TransferRoot root, Exception error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            await Assert.That(current.Message).DoesNotContain(Path.GetFileName(root.Path)).And.DoesNotContain(Name);
        }
    }

    /// <summary>Returns few bytes for each read, so that characters and escapes cross the blocks.</summary>
    /// <param name="bytes">Input.</param>
    /// <param name="size">Largest block.</param>
    private sealed class ChunkedStream(byte[] bytes, int size) : MemoryStream(bytes)
    {
        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(size, buffer.Length)], cancellationToken);
    }
}
