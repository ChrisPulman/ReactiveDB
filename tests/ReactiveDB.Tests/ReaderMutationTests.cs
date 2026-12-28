// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace ReactiveDB.Tests;

/// <summary>Seeded mutations of files for the Avro, ORC, XLSX and SQL file readers, with a limit for the time and the allocation of each file.</summary>
[NotInParallel]
public sealed class ReaderMutationTests
{
    /// <summary>Changed files for each seed of a reader that reads memory.</summary>
    private const int MemoryCases = 1200;

    /// <summary>Changed workbooks for each seed.</summary>
    private const int WorkbookCases = 400;

    /// <summary>Changed files for each seed of the SQL readers, which use the disk.</summary>
    private const int FileCases = 48;

    /// <summary>Largest allocation for a changed file of some hundred bytes.</summary>
    private const long MaximumBytes = 64L * 1024 * 1024;

    /// <summary>Largest allocation for a changed workbook, which can declare a range of sixteen million blank cells.</summary>
    private const long MaximumWorkbookBytes = 256L * 1024 * 1024;

    /// <summary>Largest file that is read as a whole.</summary>
    private const int MaximumFile = 1 << 20;

    /// <summary>First seed.</summary>
    private const uint First = 41_077;

    /// <summary>Second seed.</summary>
    private const uint Second = 90_821;

    /// <summary>One of this many Avro files is changed anywhere, and the others behind their schema.</summary>
    private const int HeaderPeriod = 3;

    /// <summary>Position of the first projected row.</summary>
    private const int WindowOffset = 3;

    /// <summary>Projected rows.</summary>
    private const int WindowRows = 6;

    /// <summary>File that the SQL readers read.</summary>
    private const string Input = "input";

    /// <summary>Statements that read a CSV file.</summary>
    private static readonly string[] CsvStatements =
    [
        "SELECT * FROM read_csv('input')",
        "SELECT * FROM read_csv_auto('input')",
        "SELECT * FROM read_csv('input', all_varchar=true, ignore_errors=true, null_padding=true)",
        "SELECT * FROM read_csv('input', header=true, columns={'id': 'INTEGER', 'name': 'VARCHAR', 'at': 'TIMESTAMP', 'score': 'DOUBLE'})",
        "COPY target FROM 'input' (FORMAT csv, HEADER)",
        "SELECT * FROM read_blob('input')",
    ];

    /// <summary>Statements that read a JSON file.</summary>
    private static readonly string[] JsonStatements =
    [
        "SELECT * FROM read_json('input')",
        "SELECT * FROM read_json_auto('input')",
        "SELECT * FROM read_ndjson('input')",
        "SELECT * FROM read_json_objects('input')",
        "SELECT * FROM read_ndjson_objects('input')",
        "COPY target FROM 'input' (FORMAT json)",
    ];

    /// <summary>Statements that read a Parquet file.</summary>
    private static readonly string[] ParquetStatements =
    [
        "SELECT * FROM read_parquet('input')",
        "SELECT count(*) FROM read_parquet('input') WHERE id > 2",
        "SELECT * FROM parquet_schema('input')",
        "SELECT * FROM parquet_metadata('input')",
        "SELECT * FROM parquet_file_metadata('input')",
        "COPY target FROM 'input' (FORMAT parquet)",
    ];

    /// <summary>Valid CSV files.</summary>
    private static readonly string[] CsvSeeds =
    [
        "id,name,at,score\n1,\"a \"\"q\"\" é\",2024-01-02,1.5\n2,,2024-02-03 04:05:06,-2e3\n3,\"line\nbreak\",,\n",
        "id;name;at;score\r\n1;x;2024-01-02;1.5\r\n2;y;;\r\n",
    ];

    /// <summary>Valid JSON files.</summary>
    private static readonly string[] JsonSeeds =
    [
        """
        {"id":1,"name":"a \u00e9 \ud83d\ude00","list":[1,2.5,null],"o":{"x":true}}
        {"id":2,"name":null,"list":[],"o":{"x":false,"y":"z"}}
        """,
        """[{"id":1,"name":"a é","score":-1e3},{"id":2,"at":"2024-01-02","score":12345678901234567890}]""",
    ];

    /// <summary>Fields that <see cref="AvroFile"/> projects.</summary>
    private static readonly string[] AvroColumns = ["i", "m"];

    /// <summary>Fields of the logical records.</summary>
    private static readonly string[] LogicalColumns = ["day", "id"];

    /// <summary>Columns that the SQL readers of the other formats declare.</summary>
    private static readonly Dictionary<string, string> Declared = new() { ["id"] = "BIGINT", ["name"] = "VARCHAR" };

    /// <summary>Every Avro reader decodes a changed file or raises an error of its documentation.</summary>
    /// <param name="seed">Seed of the changes.</param>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments(First)]
    [Arguments(Second)]
    public async Task AvroFilesStayWithinLimits(uint seed, CancellationToken token)
    {
        var mutator = new BoundedMutator(seed);
        var seeds = await ReaderMutationSeeds.AvroAsync();
        await CheckAsync(
            Mutate(seeds, MemoryCases, file => MutateAvro(mutator, file)),
            MaximumBytes,
            static error => error is InvalidDataException or EndOfStreamException or JsonException,
            [
                static (file, stop) => MalformedInputHarness.DrainAsync(AvroFile.ReadAsync(new MemoryStream(file), stop)),
                static (file, stop) => MalformedInputHarness.DrainAsync(AvroFile.ReadLogicalAsync(new MemoryStream(file), stop)),
                static (file, stop) => MalformedInputHarness.DrainAsync(AvroFile.ReadResolvedAsync(new MemoryStream(file), ReaderMutationSeeds.AvroSchema, stop)),
                static (file, stop) => MalformedInputHarness.DrainAsync(AvroFile.ReadResolvedLogicalAsync(new MemoryStream(file), ReaderMutationSeeds.LogicalSchema, stop)),
                ReadIndexedAvroAsync,
            ],
            token);
    }

    /// <summary>Every ORC reader decodes a changed file or raises an error of its documentation.</summary>
    /// <param name="seed">Seed of the changes.</param>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments(First)]
    [Arguments(Second)]
    public async Task OrcFilesStayWithinLimits(uint seed, CancellationToken token)
    {
        var window = new OrcReadOptions { Offset = WindowOffset, Limit = WindowRows };
        await CheckAsync(
            Mutate(await ReaderMutationSeeds.OrcAsync(), MemoryCases, new BoundedMutator(seed).Mutate),
            MaximumBytes,
            static error => error is FormatException or NotSupportedException,
            [
                static (file, stop) => OrcFile.ReadMetadataAsync(new MemoryStream(file), stop),
                static (file, stop) => MalformedInputHarness.DrainAsync(OrcFile.ReadAsync(new MemoryStream(file), stop)),
                static (file, stop) => MalformedInputHarness.DrainAsync(OrcFile.ReadBatchesAsync(new MemoryStream(file), stop)),
                (file, stop) => MalformedInputHarness.DrainAsync(OrcFile.ReadAsync(new MemoryStream(file), window, stop)),
            ],
            token);
    }

    /// <summary>Every XLSX reader decodes a changed workbook or raises an error of its documentation.</summary>
    /// <param name="seed">Seed of the changes.</param>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments(First)]
    [Arguments(Second)]
    public async Task WorkbooksStayWithinLimits(uint seed, CancellationToken token)
    {
        var mutator = new WorkbookMutator(new(seed));
        await CheckAsync(
            Mutate(await ReaderMutationSeeds.WorkbooksAsync(), WorkbookCases, mutator.Mutate),
            MaximumWorkbookBytes,
            static error => error is InvalidDataException or XmlException or NotSupportedException,
            [
                static (file, stop) => ExcelWorkbook.ReadSheetNamesAsync(new MemoryStream(file), stop),
                static (file, stop) => MalformedInputHarness.DrainAsync(ExcelWorkbook.ReadAllAsync(new MemoryStream(file), stop)),
                static (file, stop) => MalformedInputHarness.DrainAsync(ExcelWorkbook.ReadAllTypedAsync(new MemoryStream(file), stop)),
                static (file, stop) => MalformedInputHarness.DrainAsync(ExcelWorkbook.ReadRangeTypedAsync(new MemoryStream(file), "A1:D9", stop)),
                ReadTablesAsync,
                ReadDefinedRangesAsync,
            ],
            token);
    }

    /// <summary>The SQL readers for text decode a changed file or raise an error of their documentation.</summary>
    /// <param name="format">Name of the format.</param>
    /// <param name="seed">Seed of the changes.</param>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("csv", First)]
    [Arguments("csv", Second)]
    [Arguments("json", First)]
    [Arguments("json", Second)]
    [Arguments("parquet", First)]
    [Arguments("parquet", Second)]
    public async Task SqlFilesStayWithinLimits(string format, uint seed, CancellationToken token)
    {
        using var root = new TransferRoot();
        var statements = format switch { "csv" => CsvStatements, "json" => JsonStatements, _ => ParquetStatements };
        await CheckAsync(
            Mutate(await SeedsAsync(format), FileCases, new BoundedMutator(seed).Mutate),
            MaximumBytes,
            static error => error is FormatException or JsonException or NotSupportedException || IsProtected(error),
            Array.ConvertAll(statements, statement => (Func<byte[], CancellationToken, Task>)((file, stop) => ReadFileAsync(root, statement, new(MaximumFile), file, stop))),
            token);
    }

    /// <summary>Whole files as text keep the documented error of the decoder.</summary>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task WholeTextStaysWithinLimits(CancellationToken token)
    {
        using var root = new TransferRoot();
        await CheckAsync(
            Mutate(await SeedsAsync("csv"), FileCases, new BoundedMutator(First).Mutate),
            MaximumBytes,
            static error => error is DecoderFallbackException,
            [(file, stop) => ReadFileAsync(root, "SELECT * FROM read_text('input')", new(MaximumFile), file, stop)],
            token);
    }

    /// <summary>The SQL readers of the optional formats keep the errors of their readers.</summary>
    /// <param name="format">Name of the format.</param>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("avro")]
    [Arguments("orc")]
    [Arguments("xlsx")]
    public async Task RegisteredSqlReadersStayWithinLimits(string format, CancellationToken token)
    {
        using var root = new TransferRoot();
        var reader = format switch { "avro" => AvroFile.CreateSqlReader(Declared), "orc" => OrcFile.CreateSqlReader(Declared), _ => ExcelWorkbook.CreateSqlReader(Declared) };
        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { [$"read_{format}"] = reader } };
        var mutator = new BoundedMutator(First);
        var file = await ReaderMutationSeeds.SmallAsync(format);
        await CheckAsync(
            Mutate([file], FileCases * WindowOffset, format == "xlsx" ? new WorkbookMutator(mutator).Mutate : mutator.Mutate),
            MaximumWorkbookBytes,
            static error => error is FormatException or InvalidDataException or EndOfStreamException or JsonException or XmlException or NotSupportedException,
            [(input, stop) => ReadFileAsync(root, $"SELECT * FROM read_{format}('input') WHERE id > 0", options, input, stop)],
            token);
    }

    /// <summary>The limits themselves find readers that do not end, allocate too much or raise another error.</summary>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task LimitsFindEveryKindOfFailure(CancellationToken token)
    {
        const int limit = 1 << 20;
        var harness = new LimitedInputHarness(limit, TimeSpan.FromSeconds(1));
        byte[][] inputs = [[0], [1]];
        var hanging = await harness.ClassifyAsync(inputs, static (_, stop) => Task.Delay(Timeout.Infinite, stop), static _ => true, token);
        await Assert.That(string.Join('|', hanging.Failures)).IsEqualTo("case 0 did not end [00]");
        var large = await harness.ClassifyAsync(inputs, static (input, _) => AllocateAsync(limit * (input[0] + 1)), static _ => true, token);
        await Assert.That(large.Failures.Count).IsEqualTo(inputs.Length);
        await Assert.That(large.Failures[0]).StartsWith("case 0 allocated ");
        var wrong = await harness.ClassifyAsync(inputs, static (_, _) => throw new InvalidOperationException("wrong"), static error => error is FormatException, token);
        await Assert.That(wrong.Failures[1]).IsEqualTo("case 1 System.InvalidOperationException: wrong [01]");
        await Assert.That(wrong.Rejected).IsEqualTo(inputs.Length);
    }

    /// <summary>Allocates an array.</summary>
    /// <param name="length">Bytes.</param>
    /// <returns>Completion.</returns>
    private static async Task AllocateAsync(int length)
    {
        await using var stream = new MemoryStream(length);
        await stream.FlushAsync();
    }

    /// <summary>Runs the readers one after the other.</summary>
    /// <param name="inputs">Changed files.</param>
    /// <param name="maximumBytes">Largest allocation for one file.</param>
    /// <param name="isDocumented">Whether the readers document an error.</param>
    /// <param name="readers">Readers.</param>
    /// <param name="token">Timeout.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(byte[][] inputs, long maximumBytes, Func<Exception, bool> isDocumented, Func<byte[], CancellationToken, Task>[] readers, CancellationToken token)
    {
        var harness = new LimitedInputHarness(maximumBytes, LimitedInputHarness.ReaderTime);
        var accepted = 0;
        var rejected = 0;
        foreach (var reader in readers)
        {
            var result = await harness.ClassifyAsync(inputs, reader, isDocumented, token);
            await Assert.That(result.Failures).IsEmpty();
            accepted += result.Accepted;
            rejected += result.Rejected;
        }

        // Files that are all refused at their first byte would prove nothing.
        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Changes files in turn. The valid files come first, so that the readers are proven to accept them.</summary>
    /// <param name="seeds">Valid files.</param>
    /// <param name="count">Number of changed files.</param>
    /// <param name="mutate">Change.</param>
    /// <returns>Valid and changed files.</returns>
    private static byte[][] Mutate(List<byte[]> seeds, int count, Func<byte[], byte[]> mutate)
    {
        var files = new List<byte[]>(seeds);
        for (var index = 0; index < count; index++)
        {
            files.Add(mutate(seeds[index % seeds.Count]));
        }

        return [.. files];
    }

    /// <summary>Changes an Avro file, mostly behind the schema, because a change in the schema hides the blocks.</summary>
    /// <param name="mutator">Changes.</param>
    /// <param name="file">Valid file.</param>
    /// <returns>Changed file.</returns>
    private static byte[] MutateAvro(BoundedMutator mutator, byte[] file)
    {
        if (mutator.Next(HeaderPeriod) == 0)
        {
            return mutator.Mutate(file);
        }

        var end = file.AsSpan().LastIndexOf("]}"u8) + "]}"u8.Length;
        return [.. file[..end], .. mutator.Mutate(file[end..])];
    }

    /// <summary>Reads an index and projected columns.</summary>
    /// <param name="file">Avro file.</param>
    /// <param name="stop">Cancellation.</param>
    /// <returns>Completion.</returns>
    private static async Task ReadIndexedAvroAsync(byte[] file, CancellationToken stop)
    {
        await using var stream = new MemoryStream(file);
        var index = await AvroFile.ReadIndexAsync(stream, stop);
        _ = await MalformedInputHarness.DrainAsync(AvroFile.ReadRangeLogicalAsync(stream, index, 0, index.RecordCount, stop));
        foreach (var columns in new[] { AvroColumns, LogicalColumns })
        {
            // A changed schema can lack a column, which is an error of the caller.
            if (Array.TrueForAll(columns, column => index.WriterSchema.Contains($"\"{column}\"", StringComparison.Ordinal)))
            {
                _ = await MalformedInputHarness.DrainAsync(AvroFile.ReadColumnsLogicalAsync(stream, index, columns, stop));
            }
        }
    }

    /// <summary>Reads the rows of every table.</summary>
    /// <param name="file">Workbook.</param>
    /// <param name="stop">Cancellation.</param>
    /// <returns>Completion.</returns>
    private static async Task ReadTablesAsync(byte[] file, CancellationToken stop)
    {
        foreach (var table in await ExcelWorkbook.ReadTablesAsync(new MemoryStream(file), stop))
        {
            _ = await MalformedInputHarness.DrainAsync(ExcelWorkbook.ReadTableTypedAsync(new MemoryStream(file), table.Name, stop));
        }
    }

    /// <summary>Reads the cells of every defined name.</summary>
    /// <param name="file">Workbook.</param>
    /// <param name="stop">Cancellation.</param>
    /// <returns>Completion.</returns>
    private static async Task ReadDefinedRangesAsync(byte[] file, CancellationToken stop)
    {
        foreach (var name in await ExcelWorkbook.ReadDefinedNamesAsync(new MemoryStream(file), stop))
        {
            _ = await MalformedInputHarness.DrainAsync(name.ReadRangeAsync(new MemoryStream(file), stop));
        }
    }

    /// <summary>Runs one statement on a file.</summary>
    /// <param name="root">Folder of the file.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="options">Reader options.</param>
    /// <param name="file">Contents.</param>
    /// <param name="stop">Cancellation.</param>
    /// <returns>Completion.</returns>
    private static async Task ReadFileAsync(TransferRoot root, string sql, FileQueryOptions options, byte[] file, CancellationToken stop)
    {
        await File.WriteAllBytesAsync(root.Combine(Input), file, stop);
        var database = root.Create();
        if (!sql.StartsWith("COPY", StringComparison.Ordinal))
        {
            _ = await MalformedInputHarness.DrainAsync(database.Current.QueryFilesSqlAsync(sql, root.Path, options, stop));
            return;
        }

        _ = await database.ExecuteSqlAsync("CREATE TABLE target (id INTEGER, name VARCHAR, at TIMESTAMP, score DOUBLE)", stop);
        _ = await database.ExecuteSqlAsync(sql, stop);
    }

    /// <summary>Recognizes the documented errors of a Parquet file that a change marks as encrypted.</summary>
    /// <param name="error">Error.</param>
    /// <returns>Whether the file needs a key.</returns>
    private static bool IsProtected(Exception error) =>
        (error is InvalidOperationException && error.Message.StartsWith("ParquetKeyRequired:", StringComparison.Ordinal))
        || (error is CryptographicException && error.Message.StartsWith("ParquetAuthenticationFailed:", StringComparison.Ordinal));

    /// <summary>Gets the valid files of a format.</summary>
    /// <param name="format">Name of the format.</param>
    /// <returns>Files.</returns>
    private static async Task<List<byte[]>> SeedsAsync(string format)
    {
        if (format != "parquet")
        {
            return new List<string>(format == "csv" ? CsvSeeds : JsonSeeds).ConvertAll(Encoding.UTF8.GetBytes);
        }

        var files = new List<byte[]>();
        foreach (var compression in Enum.GetValues<ParquetCompression>())
        {
            files.Add(await MalformedInputHarness.CreateParquetAsync(compression, true));
            files.Add(await MalformedInputHarness.CreateParquetAsync(compression, false));
        }

        return files;
    }
}
