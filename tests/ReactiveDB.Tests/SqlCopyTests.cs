// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL COPY TO and COPY FROM through a host-granted file root.</summary>
public sealed class SqlCopyTests
{
    /// <summary>Two rows.</summary>
    private const long Two = 2;

    /// <summary>Three rows.</summary>
    private const long Three = 3;

    /// <summary>Rows in the large JSON array.</summary>
    private const long Large = 2000;

    /// <summary>Rows in the cancellation input.</summary>
    private const int CancelRows = 400_000;

    /// <summary>Delay before cancellation.</summary>
    private const int CancelDelay = 20;

    /// <summary>Parquet format name.</summary>
    private const string ParquetName = "parquet";

    /// <summary>One-column table.</summary>
    private const string Single = "CREATE TABLE t (id INTEGER)";

    /// <summary>Load input file.</summary>
    private const string Input = "in.csv";

    /// <summary>Load statement.</summary>
    private const string Load = "COPY t FROM 'in.csv'";

    /// <summary>Scalar columns every format stores.</summary>
    private const string Portable = "id INTEGER PRIMARY KEY, big BIGINT, ratio DOUBLE, real REAL, flag BOOLEAN, label VARCHAR, day DATE, payload BLOB, key UUID";

    /// <summary>Columns that CSV and JSON store as canonical text.</summary>
    private const string Textual = ", amount DECIMAL(18,3), stamp TIMESTAMP";

    /// <summary>Ordered projection of the source table.</summary>
    private const string Ordered = "SELECT * FROM src ORDER BY id";

    /// <summary>Round-trips types, nulls, empty strings and quoted text through every format.</summary>
    /// <param name="format">Format name.</param>
    /// <param name="file">Destination file.</param>
    /// <param name="options">Option list.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("csv", "src.csv", "")]
    [Arguments("csv", "src.data", "(FORMAT 'csv', HEADER false, DELIMITER ';', QUOTE '''')")]
    [Arguments("json", "src.jsonl", "")]
    [Arguments("json", "src.json", "(FORMAT json, ARRAY)")]
    [Arguments("parquet", "src.parquet", "")]
    [Arguments("parquet", "src.bin", "(FORMAT PARQUET, COMPRESSION zstd)")]
    public async Task RoundTripsEveryFormat(string format, string file, string options)
    {
        using var root = new TransferRoot();
        var declaration = format == ParquetName ? Portable : Portable + Textual;
        var extra = format == ParquetName ? string.Empty : ", 1234567.125, TIMESTAMP '2024-01-02 03:04:05.123456'";
        var nulls = format == ParquetName ? string.Empty : ", NULL, NULL";
        _ = await root.ExecuteAsync($"CREATE TABLE src ({declaration})");
        _ = await root.ExecuteAsync(
            $"""
            INSERT INTO src VALUES
            (1, 9007199254740993, 0.1, 1.5, true, 'a,"b";' || chr(10) || 'c''d', DATE '2024-02-29', BLOB '\x00\xff', '00112233-4455-6677-8899-aabbccddeeff'{extra}),
            (2, NULL, NULL, NULL, NULL, '', NULL, NULL, NULL{nulls}),
            (3, -1, -2.5e300, -0.25, false, NULL, DATE '0001-01-01', BLOB '', '00000000-0000-0000-0000-000000000000'{extra})
            """);
        var version = root.Database.Current.Version;

        await Assert.That(await root.ExecuteAsync($"COPY src TO '{file}' {options}")).IsEqualTo(Three);
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        _ = await root.ExecuteAsync($"CREATE TABLE dst ({declaration})");
        var input = options.Replace(", ARRAY", string.Empty, StringComparison.Ordinal).Replace(", COMPRESSION zstd", string.Empty, StringComparison.Ordinal);
        await Assert.That(await root.ExecuteAsync($"COPY dst FROM '{file}' {input}")).IsEqualTo(Three);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM dst ORDER BY id"))
            .IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, Ordered));
        await Assert.That(Directory.GetFiles(root.Path).Length).IsEqualTo(1);
    }

    /// <summary>IO-08: a header and SQL null round-trip, and an empty JSON array export is valid.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExportsSpecificationExamples()
    {
        const long expectedRows = 1;
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("COPY (SELECT 1 AS id, NULL AS v) TO 'one.csv' (HEADER)");
        await Assert.That(await File.ReadAllTextAsync(root.Combine("one.csv"))).IsEqualTo("id,v\n1,\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, v VARCHAR)");
        await Assert.That(await root.ExecuteAsync("COPY t FROM 'one.csv' (FORMAT csv, HEADER true)")).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t")).IsEquivalentTo(["id=Int32:1;v=null;"]);
        await Assert.That(await root.ExecuteAsync("COPY (SELECT * FROM t WHERE id < 0) TO 'empty.json' (ARRAY true)")).IsEqualTo(0L);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("empty.json"))).IsEqualTo("[]");
        await Assert.That(await root.ExecuteAsync("COPY t TO 'empty.csv' (HEADER false)")).IsEqualTo(1L);
        await Assert.That(await root.ExecuteAsync("COPY (SELECT * FROM t WHERE id < 0) TO 'none.csv' (HEADER false)")).IsEqualTo(0L);
        await Assert.That(new FileInfo(root.Combine("none.csv")).Length).IsEqualTo(0L);
    }

    /// <summary>Column lists, comments, quoted paths, query snapshots and replaced destinations.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AppliesColumnListsAndOverwrite()
    {
        const long expectedRows = 1;
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, v VARCHAR DEFAULT 'fallback', w INTEGER)");
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (1, 'a', 10), (2, 'b', 20)");
        await Assert.That(await root.ExecuteAsync("/* export */ COPY t (w, id) TO 'it''s.csv';")).IsEqualTo(Two);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("it's.csv"))).IsEqualTo("w,id\n10,1\n20,2\n");
        _ = await root.ExecuteAsync("CREATE TABLE u (id INTEGER PRIMARY KEY, v VARCHAR DEFAULT 'fallback', w INTEGER)");
        _ = await root.ExecuteAsync("COPY u (w, id) FROM 'it''s.csv'");
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM u ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;v=String:fallback;w=Int32:10;", "id=Int32:2;v=String:fallback;w=Int32:20;"]);
        await Assert.That(async () => await root.ExecuteAsync("COPY t TO 'it''s.csv'")).Throws<IOException>();
        await Assert.That(await root.ExecuteAsync("COPY (SELECT id FROM t WHERE id = 1) TO 'it''s.csv' (OVERWRITE true)")).IsEqualTo(expectedRows);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("it's.csv"))).IsEqualTo("id\n1\n");
        await Assert.That(await root.ExecuteAsync("COPY (SELECT 1 AS x) TO 'x.csv' (OVERWRITE false)")).IsEqualTo(1L);
    }

    /// <summary>JSON writes exact numbers natively, non-finite values as text and large arrays in flushed blocks.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WritesJsonValues()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(
            "COPY (SELECT CAST('nan' AS DOUBLE) AS d, CAST('nan' AS REAL) AS f, CAST(2.5 AS REAL) AS g, 7::TINYINT AS i, 1.50::DECIMAL(4,2) AS m) TO 'v.json'");
        var text = await File.ReadAllTextAsync(root.Combine("v.json"));
        await Assert.That(text).StartsWith("{\"d\":\"").And.Contains("\"g\":2.5,\"i\":7,\"m\":1.50}\n");
        await Assert.That(await root.ExecuteAsync("COPY (SELECT i, repeat('x', 100) AS pad FROM range(2000) r(i)) TO 'big.json' (ARRAY true)")).IsEqualTo(Large);
        _ = await root.ExecuteAsync("CREATE TABLE big (i BIGINT, pad VARCHAR)");
        await Assert.That(await root.ExecuteAsync("COPY big FROM 'big.json'")).IsEqualTo(Large);
    }

    /// <summary>JSON input maps nested values to JSON text and missing keys to null; Parquet maps missing columns to null.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsJsonAndParquetFields()
    {
        const long expectedRows = 0;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("in.ndjson"), "{\"id\":1,\"doc\":{\"a\":[1,2]}}\n{\"ID\":2}\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, doc VARCHAR)");
        _ = await root.ExecuteAsync("COPY t FROM 'in.ndjson'");
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;doc=String:{\"a\":[1,2]};", "id=Int32:2;doc=null;"]);
        _ = await root.ExecuteAsync("COPY (SELECT id FROM t) TO 'ids.parquet'");
        _ = await root.ExecuteAsync("CREATE TABLE p (id INTEGER, doc VARCHAR)");
        await Assert.That(await root.ExecuteAsync("COPY p FROM 'ids.parquet'")).IsEqualTo(Two);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT count(*) AS n FROM p WHERE doc IS NULL")).IsEquivalentTo(["n=Int64:2;"]);
        await Assert.That(await root.ExecuteAsync("COPY (SELECT * FROM p WHERE id < 0) TO 'empty.parquet'")).IsEqualTo(expectedRows);
        await Assert.That(await root.ExecuteAsync("COPY (PIVOT (VALUES ('a'),('b')) t(k) ON k) TO 'pivot.csv'")).IsEqualTo(1L);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("pivot.csv"))).IsEqualTo("a,b\n1,1\n");
    }

    /// <summary>Every Parquet codec name writes a file that loads back.</summary>
    /// <param name="codec">Codec option value.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("uncompressed")]
    [Arguments("none")]
    [Arguments("snappy")]
    [Arguments("gzip")]
    [Arguments("brotli")]
    [Arguments("lz4")]
    [Arguments("lz4_raw")]
    [Arguments("zstd")]
    [Arguments("ZStandard")]
    public async Task WritesEveryParquetCodec(string codec)
    {
        const long expectedRows = 1;
        using var root = new TransferRoot();
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT 1 AS id, 'x' AS v) TO 'c.parquet' (COMPRESSION '{codec}')")).IsEqualTo(expectedRows);
        _ = await root.ExecuteAsync("CREATE TABLE c (id INTEGER, v VARCHAR)");
        await Assert.That(await root.ExecuteAsync("COPY c FROM 'c.parquet'")).IsEqualTo(1L);
    }

    /// <summary>Unknown, repeated, malformed and inapplicable options fail before any file is written.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("COPY t TO 'x.csv' (CODEPAGE 1)")]
    [Arguments("COPY t TO 'x.csv' (HEADER, HEADER)")]
    [Arguments("COPY t TO 'x.csv' (HEADER = true)")]
    [Arguments("COPY t TO 'x.csv' (FORMAT xml)")]
    [Arguments("COPY t TO 'x.txt'")]
    [Arguments("COPY t TO 'x.json' (HEADER true)")]
    [Arguments("COPY t TO 'x.csv' (ARRAY true)")]
    [Arguments("COPY t TO 'x.csv' (COMPRESSION snappy)")]
    [Arguments("COPY t TO 'x.csv' (QUOTE '\"', SEP ';;')")]
    [Arguments("COPY t TO 'x.csv' (DELIM ';', HEADER maybe)")]
    [Arguments("COPY t TO 'x.parquet' (COMPRESSION lzo)")]
    [Arguments("COPY t TO 'x.csv' (OVERWRITE yes)")]
    [Arguments("COPY t FROM 'x.csv' (OVERWRITE true)")]
    [Arguments("EXPORT DATABASE 'x' (HEADER false)")]
    [Arguments("COPY (SELECT 1) FROM 'x.csv'")]
    [Arguments("COPY t TO x.csv")]
    public async Task RejectsInvalidOptions(string sql)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Single);
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<FormatException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Remote, URL and glob paths fail deterministically without echoing the path.</summary>
    /// <param name="path">Path literal.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("https://host/secret.csv")]
    [Arguments("s3://bucket/secret.csv")]
    [Arguments(@"\\server\secret.csv")]
    [Arguments("//server/secret.csv")]
    [Arguments("sub*/secret.csv")]
    [Arguments("secret*.csv")]
    [Arguments("secret?.csv")]
    [Arguments("[s]ecret.csv")]
    [Arguments("{secret}.csv")]
    public async Task RejectsRemoteAndGlobPaths(string path)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Single);
        foreach (var sql in new string[] { $"COPY t TO '{path}'", $"COPY t FROM '{path}'", $"EXPORT DATABASE '{path}'", $"IMPORT DATABASE '{path}'" })
        {
            if (sql.StartsWith("COPY t FROM", StringComparison.Ordinal) && (path == "secret*.csv" || path == "secret?.csv"))
            {
                await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<FileNotFoundException>();
                continue;
            }

            var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await root.ExecuteAsync(sql));
            await Assert.That(error!.Message).StartsWith("InterchangeUnsupported: ").And.DoesNotContain("secret");
        }
    }

    /// <summary>Paths that leave the root or pass through a link are refused.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConfinesPathsToTheRoot()
    {
        const long expectedRows = 0;
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Single);
        var sibling = $"../{Path.GetFileName(root.Path)}2/x.csv";
        foreach (var path in new[] { "../x.csv", ".", sibling })
        {
            await Assert.That(async () => await root.ExecuteAsync($"COPY t TO '{path}'")).Throws<UnauthorizedAccessException>();
        }

        var target = Directory.CreateTempSubdirectory();
        try
        {
            _ = Directory.CreateSymbolicLink(root.Combine("link"), target.FullName);
            await Assert.That(async () => await root.ExecuteAsync("COPY t TO 'link/x.csv'")).Throws<UnauthorizedAccessException>();
            await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'link/*.csv'")).Throws<UnauthorizedAccessException>();
            await Assert.That(Directory.GetFiles(target.FullName)).IsEmpty();
        }
        finally
        {
            target.Delete(true);
        }

        _ = Directory.CreateDirectory(root.Combine("sub"));
        await Assert.That(await root.ExecuteAsync("COPY t TO 'sub/x.csv'")).IsEqualTo(expectedRows);
        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM '1x:y.csv'")).Throws<IOException>();
        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'a b:c.csv'")).Throws<IOException>();
    }

    /// <summary>Wildcard and list inputs respect the granted root before inserting rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConfinesWildcardAndListInputs()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Single);
        await File.WriteAllTextAsync(root.Combine(Input), "id\n1\n");
        var version = root.Database.Current.Version;
        foreach (var path in new[] { "../*.csv", "../?.csv", $"../{Path.GetFileName(root.Path)}2/*.csv" })
        {
            await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM '{path}'")).Throws<UnauthorizedAccessException>();
            await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM ['in.csv', '{path}']")).Throws<UnauthorizedAccessException>();
        }

        foreach (var path in new[] { "https://host/secret*.csv", "s3://bucket/secret?.csv", "//server/secret*.csv" })
        {
            await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM '{path}'")).Throws<NotSupportedException>();
            await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM ['in.csv', '{path}']")).Throws<NotSupportedException>();
        }

        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t")).IsEmpty();
    }

    /// <summary>The grant must name an existing directory that is not a file-system root, and null revokes it.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValidatesTheGrant()
    {
        using var root = new TransferRoot();
        var database = root.Database;
        await Assert.That(database.FileTransferRoot).IsEqualTo(root.Path);
        await Assert.That(() => database.FileTransferRoot = root.Combine("missing")).Throws<DirectoryNotFoundException>();
        await Assert.That(() => database.FileTransferRoot = Path.GetPathRoot(root.Path)).Throws<ArgumentException>();
        database.FileTransferRoot = null;
        await Assert.That(database.FileTransferRoot).IsNull();
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await database.ExecuteSqlAsync("COPY (SELECT 1) TO 'x.csv'", CancellationToken.None));
        await Assert.That(error!.Message).Contains("FileTransferRoot");
    }

    /// <summary>Missing sources, tables and views fail without changing the catalog.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsMissingSourcesAndTargets()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(Single);
        _ = await root.ExecuteAsync("CREATE VIEW v AS SELECT * FROM t");
        _ = await root.ExecuteAsync("COPY t TO 't.csv'");
        var version = root.Database.Current.Version;
        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'missing.csv'")).Throws<FileNotFoundException>();
        await Assert.That(async () => await root.ExecuteAsync("COPY missing FROM 't.csv'")).Throws<KeyNotFoundException>();
        await Assert.That(async () => await root.ExecuteAsync("COPY missing TO 'm.csv'")).Throws<KeyNotFoundException>();
        await Assert.That(async () => await root.ExecuteAsync("COPY v FROM 't.csv'")).Throws<FormatException>();
        await Assert.That(async () => await root.ExecuteAsync("COPY t (nope) FROM 't.csv'")).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
    }

    /// <summary>Conversion, width and constraint failures roll back every row of the statement.</summary>
    /// <param name="content">CSV content.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("id,v\n10,a\n11,b\noops,c\n")]
    [Arguments("id,v\n10,a\n11\n")]
    [Arguments("id,v\n10,a\n1,duplicate\n")]
    [Arguments("id,v\n10,a\n\"\",empty\n")]
    public async Task FailedLoadsAreAtomic(string content)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, v VARCHAR NOT NULL)");
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (1, 'kept')");
        await File.WriteAllTextAsync(root.Combine(Input), content);
        var version = root.Database.Current.Version;
        await Assert.That(async () => await root.ExecuteAsync(Load)).Throws<Exception>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        _ = await root.Database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("INSERT INTO t VALUES (2, 'staged')", token);
                await Assert.That(async () => await transaction.ExecuteSqlAsync(Load, token)).Throws<Exception>();
            },
            CancellationToken.None);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t ORDER BY id")).IsEquivalentTo(["id=Int32:1;", "id=Int32:2;"]);
    }

    /// <summary>Cancellation during a load or an export leaves no rows and no published or staged file.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationLeavesNoTrace()
    {
        using var root = new TransferRoot();
        var csv = new StringBuilder("id,v\n");
        for (var index = 0; index < CancelRows; index++)
        {
            _ = csv.Append(index).Append(",value\n");
        }

        await File.WriteAllTextAsync(root.Combine(Input), csv.ToString());
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, v VARCHAR)");
        using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(CancelDelay)))
        {
            await Assert.That(async () => await root.Database.ExecuteSqlAsync(Load, cancellation.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT count(*) AS n FROM t")).IsEquivalentTo(["n=Int64:0;"]);
        using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(CancelDelay)))
        {
            await Assert.That(async () => await root.Database.ExecuteSqlAsync("COPY (SELECT i, repeat('x', 20) AS v FROM range(2000000) r(i)) TO 'out.json'", cancellation.Token))
                .Throws<OperationCanceledException>();
        }

        await Assert.That(Directory.GetFiles(root.Path)).IsEquivalentTo([root.Combine(Input)]);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await root.Database.ExecuteSqlAsync("COPY t TO 'out.csv'", canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Values without a supported file representation fail before any output is published.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("COPY (SELECT [1, 2] AS l) TO 'x.csv'")]
    [Arguments("COPY (SELECT 1.5::DECIMAL(4,2) AS m) TO 'x.parquet'")]
    public async Task RejectsUnsupportedValues(string sql)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<NotSupportedException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Writes SQL structs as JSON objects in line and array output.</summary>
    /// <param name="options">JSON framing options.</param>
    /// <param name="expected">Exact nested JSON output.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("", "{\"s\":{\"a\":1}}\n")]
    [Arguments("(ARRAY true)", "[{\"s\":{\"a\":1}}]")]
    public async Task WritesJsonStructValues(string options, string expected)
    {
        using var root = new TransferRoot();
        var version = root.Database.Current.Version;
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT {{'a': 1}} AS s) TO 'x.json' {options}")).IsEqualTo(1L);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("x.json"))).IsEqualTo(expected);
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(Directory.GetFiles(root.Path)).IsEquivalentTo([root.Combine("x.json")]);
    }

    /// <summary>A file database transfers through the same grant without committing a version for COPY TO.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FileDatabaseTransfers()
    {
        using var root = new TransferRoot();
        await using var database = await DatabaseFile.OpenAsync(root.Combine("db"), new(), CancellationToken.None);
        await Assert.That(database.FileTransferRoot).IsNull();
        database.FileTransferRoot = root.Path;
        await Assert.That(database.FileTransferRoot).IsEqualTo(root.Path);
        _ = await database.ExecuteSqlAsync(Single, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1), (2)", CancellationToken.None);
        var version = database.Current.Version;
        await Assert.That(await database.ExecuteSqlAsync("COPY t TO 't.csv'", CancellationToken.None)).IsEqualTo(Two);
        await Assert.That(database.Current.Version).IsEqualTo(version);
        await Assert.That(await database.ExecuteSqlAsync("COPY t FROM 't.csv'", CancellationToken.None)).IsEqualTo(Two);
        await Assert.That(database.Current.Version).IsEqualTo(version + 1);
    }
}
