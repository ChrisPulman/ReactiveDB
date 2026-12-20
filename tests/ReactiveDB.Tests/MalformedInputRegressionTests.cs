// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json.Nodes;

namespace ReactiveDB.Tests;

/// <summary>Replays retained inputs that once escaped their decoder's documented failure type.</summary>
public sealed class MalformedInputRegressionTests
{
    /// <summary>Length of the legacy SHA-256 frame prefix.</summary>
    private const int DigestBytes = 32;

    /// <summary>Retained checksum-valid checkpoints report invalid data when opened, verified or restored.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RetainedCheckpointsAreInvalidData()
    {
        var files = MalformedInputHarness.SortedFiles(MalformedInputHarness.Corpus("checkpoint"), "*.dbrx");
        await Assert.That(files.Length).IsGreaterThan(0);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var file in files)
            {
                var path = Path.Combine(directory.FullName, Path.GetFileName(file));
                File.Copy(file, path);
                await Assert.That(async () =>
                {
                    await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
                }).Throws<InvalidDataException>();
                await Assert.That(async () => await DatabaseIntegrity.CheckAsync(path, new(), CancellationToken.None)).Throws<InvalidDataException>();
                await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(await File.ReadAllBytesAsync(file));
                var restored = Path.Combine(directory.FullName, $"restored-{Path.GetFileName(file)}");
                await using (var source = File.OpenRead(file))
                {
                    await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, restored, new(), CancellationToken.None)).Throws<InvalidDataException>();
                }

                await Assert.That(File.Exists(restored)).IsFalse();
                await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp")).IsEmpty();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Retained Parquet inputs report <see cref="FormatException"/> when their rows are read.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RetainedParquetFilesAreFormatErrors()
    {
        var files = MalformedInputHarness.SortedFiles(MalformedInputHarness.Corpus("parquet"), "*.parquet");
        await Assert.That(files.Length).IsGreaterThan(0);
        foreach (var file in files)
        {
            var bytes = await File.ReadAllBytesAsync(file);
            await Assert.That(async () => await MalformedInputHarness.DrainAsync(Parquet.ReadAsync(new MemoryStream(bytes), CancellationToken.None))).Throws<FormatException>();
        }
    }

    /// <summary>Retained SQL statements report <see cref="FormatException"/> rather than serializer exceptions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RetainedSqlStatementsAreFormatErrors()
    {
        var files = MalformedInputHarness.SortedFiles(MalformedInputHarness.Corpus("sql"), "*.sql");
        await Assert.That(files.Length).IsGreaterThan(0);
        var database = new Database();
        foreach (var file in files)
        {
            var sql = (await File.ReadAllTextAsync(file)).Trim();
            await Assert.That(async () => await MalformedInputHarness.DrainAsync(database.Current.QuerySql(sql, CancellationToken.None))).Throws<FormatException>();
        }
    }

    /// <summary>A null index column list reports invalid data instead of a null reference.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullIndexColumnsAreInvalidData()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var seeds = await MalformedInputHarness.CreateDatabaseSeedsAsync(directory.FullName);
            const int tableIndexes = 4;
            const int indexColumns = 2;
            var root = JsonNode.Parse(seeds.Legacy.AsSpan(DigestBytes))!.AsArray();
            var table = Table(root, "items");
            var index = table[tableIndexes]![0]!.AsArray();
            await Assert.That(index[0]!.GetValue<string>()).IsEqualTo("items_name");
            index[indexColumns] = null;
            var path = Path.Combine(directory.FullName, "null-index.dbrx");
            await File.WriteAllBytesAsync(path, MalformedInputHarness.Frame(Encoding.UTF8.GetBytes(root.ToJsonString())));

            var exception = await Assert.That(async () =>
            {
                await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            }).Throws<InvalidDataException>();
            await Assert.That(exception!.InnerException).IsNull();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>A checksum-valid journal segment with a malformed cell reports invalid data and keeps the earlier checkpoint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MalformedJournalCellIsInvalidData()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var seeds = await MalformedInputHarness.CreateDatabaseSeedsAsync(directory.FullName);
            var path = Path.Combine(directory.FullName, "journal.dbrx");
            await File.WriteAllBytesAsync(path, seeds.Legacy);
            var wal = Directory.CreateDirectory($"{path}.wal");
            var (name, image) = seeds.Journal[0];
            var root = JsonNode.Parse(image.AsSpan(DigestBytes))!.AsArray();
            const int entry = 4;
            const int rows = 3;
            root[entry]![rows]![0] = 0;
            await File.WriteAllBytesAsync(Path.Combine(wal.FullName, name), MalformedInputHarness.Frame(Encoding.UTF8.GetBytes(root.ToJsonString())));

            var exception = await Assert.That(async () =>
            {
                await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            }).Throws<InvalidDataException>();
            await Assert.That(exception!.InnerException).IsTypeOf<InvalidOperationException>();
            await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(seeds.Legacy);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>A malformed quoted JSON path member is a SQL format error.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidQuotedJsonPathIsFormatError()
    {
        var database = new Database();
        const string sql = "SELECT json_extract('{\"a\":1}', '$.\"\\q\"')";
        await Assert.That(async () => await MalformedInputHarness.DrainAsync(database.Current.QuerySql(sql, CancellationToken.None))).Throws<FormatException>();
    }

    /// <summary>Repetition and padding beyond the runtime allocation limit overflow before allocating.</summary>
    /// <param name="sql">Statement requesting an unallocatable result.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT repeat('x', 2147483647)")]
    [Arguments("SELECT lpad('x', 2147483647, 'y')")]
    [Arguments("SELECT rpad('x', 1073741800, 'y')")]
    [Arguments("SELECT repeat([1, 2], 1073741800)")]
    [Arguments("SELECT repeat('\\x01\\x02'::BLOB, 1073741800)")]
    [Arguments("SELECT repeat('abcdefgh', 1000000000000)")]
    public async Task OversizedRepetitionOverflows(string sql)
    {
        var database = new Database();
        await Assert.That(async () => await MalformedInputHarness.DrainAsync(database.Current.QuerySql(sql, CancellationToken.None))).Throws<OverflowException>();
    }

    /// <summary>SQL text cannot read, write or load files, even when it names an existing path.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SqlTextCannotReachTheFileSystem()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var secret = Path.Combine(directory.FullName, "secret.csv");
            var output = Path.Combine(directory.FullName, "output.csv");
            await File.WriteAllTextAsync(secret, "a\nSECRET\n");
            string[] queries =
            [
                $"SELECT * FROM read_csv('{secret}')", $"SELECT * FROM read_csv_auto('{secret}')", $"SELECT * FROM read_parquet('{secret}')",
                $"SELECT * FROM read_json('{secret}')", $"SELECT * FROM read_text('{secret}')", $"SELECT * FROM read_blob('{secret}')",
                $"SELECT * FROM glob('{directory.FullName}')", $"SELECT * FROM '{secret}'",
            ];
            string[] commands =
            [
                $"COPY (SELECT 1) TO '{output}'", $"EXPORT DATABASE '{output}'", $"IMPORT DATABASE '{directory.FullName}'",
                $"ATTACH '{secret}' AS attached", $"LOAD '{secret}'", $"CREATE TABLE copied AS SELECT * FROM read_csv('{secret}')",
            ];
            var database = new Database();
            foreach (var sql in queries)
            {
                var error = await Assert.ThrowsAsync<Exception>(async () => await MalformedInputHarness.DrainAsync(database.Current.QuerySql(sql, CancellationToken.None)));
                await Assert.That(error is FormatException or NotSupportedException).IsTrue();
            }

            foreach (var sql in commands)
            {
                await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<Exception>();
            }

            using var reader = new StringReader("a\nsupplied\n");
            var schema = new Dictionary<string, Func<string, object?>>();
            await Assert.That(() => reader.QueryCsvAsync($"SELECT * FROM read_csv('{secret}')", CsvOptions.Default, schema, CancellationToken.None)).Throws<FormatException>();
            await Assert.That(File.Exists(output)).IsFalse();
            await Assert.That(database.Current.Tables.Count).IsEqualTo(0);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Finds a catalog entry by name; checkpoint entry order follows the catalog, not creation order.</summary>
    /// <param name="root">Checkpoint root array.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The table entry.</returns>
    /// <exception cref="InvalidOperationException">The table is absent.</exception>
    private static JsonArray Table(JsonArray root, string name)
    {
        foreach (var node in root)
        {
            if (node is JsonArray entry && entry[0] is JsonValue value && value.TryGetValue<string>(out var current) && current == name)
            {
                return entry;
            }
        }

        throw new InvalidOperationException(name);
    }
}
