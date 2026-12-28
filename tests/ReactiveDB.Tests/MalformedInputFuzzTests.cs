// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Bounded deterministic fuzzing of every binary, document and persisted-state decoder.</summary>
/// <remarks>
/// Each corpus uses a fixed seed and case count, so every run is reproducible. Inputs either decode or raise the
/// decoder's documented failure type. Any other exception type fails the test with the hex-encoded input, which
/// belongs in the retained corpus under Fixtures/MalformedInput once the defect is fixed.
/// </remarks>
public sealed class MalformedInputFuzzTests
{
    /// <summary>Mutations evaluated for each stream decoder.</summary>
    private const int CaseCount = 192;

    /// <summary>Mutations evaluated for each persisted database format.</summary>
    private const int DatabaseCaseCount = 48;

    /// <summary>Watchdog for each corpus, in milliseconds.</summary>
    private const int CorpusTimeout = TestHangGuard.Milliseconds;

    /// <summary>Largest JSON line accepted by the JSON Lines corpus.</summary>
    private const int MaxRecordBytes = 16;

    /// <summary>Parquet corpus seed.</summary>
    private const uint ParquetSeed = 71_993;

    /// <summary>Arrow IPC corpus seed.</summary>
    private const uint ArrowSeed = 28_411;

    /// <summary>JSON Lines corpus seed.</summary>
    private const uint JsonLinesSeed = 9_157;

    /// <summary>CSV corpus seed.</summary>
    private const uint CsvSeed = 40_127;

    /// <summary>Recovery JSON corpus seed.</summary>
    private const uint RecoverySeed = 13_331;

    /// <summary>Checkpoint byte corpus seed.</summary>
    private const uint CheckpointSeed = 52_807;

    /// <summary>Prefix of the documented schema-mismatch failure for a typed table the host did not register.</summary>
    private const string UnregisteredTable = "Register table '";

    /// <summary>Documented Parquet decoder failure.</summary>
    private static readonly Type[] ParquetFailures = [typeof(FormatException)];

    /// <summary>Documented Arrow IPC failures.</summary>
    private static readonly Type[] ArrowFailures = [typeof(FormatException), typeof(NotSupportedException)];

    /// <summary>Documented CSV failure.</summary>
    private static readonly Type[] CsvFailures = [typeof(FormatException)];

    /// <summary>Serializer failure raised for malformed JSON lines.</summary>
    private static readonly Type[] JsonLinesFailures = [typeof(JsonException)];

    /// <summary>Documented persisted-state recovery failure.</summary>
    private static readonly Type[] RecoveryFailures = [typeof(InvalidDataException)];

    /// <summary>Documented single-page checkpoint read failures.</summary>
    private static readonly Type[] PageFailures = [typeof(InvalidDataException), typeof(ArgumentOutOfRangeException)];

    /// <summary>Valid JSON Lines inputs.</summary>
    private static readonly string[] JsonLinesSeeds = ["1\n2\n3\n", "null\n4\n", "5"];

    /// <summary>Valid CSV inputs with comma and semicolon dialects.</summary>
    private static readonly string[] CsvSeeds = ["name,value\r\nalpha,1\r\nbeta,2", "a,b\n\"x,y\",\"escaped \"\"quote\"\"\"\n", "id;v\n1;'x;y'\n"];

    /// <summary>Bloom filter column path.</summary>
    private static readonly string[] BloomPath = ["name"];

    /// <summary>Parquet rows and footer metadata decode or report <see cref="FormatException"/>.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task ParquetAcceptsOrRejectsMutations(CancellationToken token)
    {
        var seeds = new List<byte[]>();
        foreach (var compression in Enum.GetValues<ParquetCompression>())
        {
            seeds.Add(await MalformedInputHarness.CreateParquetAsync(compression, false));
            seeds.Add(await MalformedInputHarness.CreateParquetAsync(compression, true));
        }

        var inputs = new BoundedMutator(ParquetSeed).MutateEach(seeds, CaseCount);
        var rows = await MalformedInputHarness.ClassifyAsync(inputs, input => ReadParquetRowsAsync(input, token), ParquetFailures, token);
        var metadata = await MalformedInputHarness.ClassifyAsync(inputs, input => ReadParquetMetadataAsync(input, token), ParquetFailures, token);

        await Assert.That(rows.Failures).IsEmpty();
        await Assert.That(metadata.Failures).IsEmpty();
        await Assert.That(rows.Accepted).IsGreaterThan(0);
        await Assert.That(rows.Rejected).IsGreaterThan(0);
    }

    /// <summary>Arrow IPC streams decode or report the documented framing and support failures.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task ArrowIpcAcceptsOrRejectsMutations(CancellationToken token)
    {
        var files = MalformedInputHarness.SortedFiles(MalformedInputHarness.Fixtures("ArrowIpc"), "*.arrow*");
        var seeds = new byte[files.Length][];
        for (var index = 0; index < files.Length; index++)
        {
            seeds[index] = await File.ReadAllBytesAsync(files[index], token);
        }

        var inputs = new BoundedMutator(ArrowSeed).MutateEach(seeds, CaseCount);
        var result = await MalformedInputHarness.ClassifyAsync(inputs, input => ReadArrowAsync(input, token), ArrowFailures, token);

        await Assert.That(result.Failures).IsEmpty();
        await Assert.That(result.Accepted).IsGreaterThan(0);
        await Assert.That(result.Rejected).IsGreaterThan(0);
    }

    /// <summary>JSON Lines records deserialize or report <see cref="JsonException"/>.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task JsonLinesAcceptsOrRejectsMutations(CancellationToken token)
    {
        var inputs = new BoundedMutator(JsonLinesSeed).MutateEach(Utf8(JsonLinesSeeds), CaseCount);
        var result = await MalformedInputHarness.ClassifyAsync(inputs, input => ReadJsonLinesAsync(input, token), JsonLinesFailures, token);

        await Assert.That(result.Failures).IsEmpty();
        await Assert.That(result.Accepted).IsGreaterThan(0);
        await Assert.That(result.Rejected).IsGreaterThan(0);
    }

    /// <summary>CSV dictionaries and CSV queries decode or report <see cref="FormatException"/>.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task CsvDictionariesAcceptOrRejectMutations(CancellationToken token)
    {
        var inputs = new BoundedMutator(CsvSeed).MutateEach(Utf8(CsvSeeds), CaseCount);
        var dictionaries = await MalformedInputHarness.ClassifyAsync(inputs, input => ReadCsvDictionariesAsync(input, token), CsvFailures, token);
        var queries = await MalformedInputHarness.ClassifyAsync(inputs, input => QueryCsvAsync(input, token), CsvFailures, token);

        await Assert.That(dictionaries.Failures).IsEmpty();
        await Assert.That(queries.Failures).IsEmpty();
        await Assert.That(dictionaries.Accepted).IsGreaterThan(0);
        await Assert.That(dictionaries.Rejected).IsGreaterThan(0);
    }

    /// <summary>SQL JSON, GeoJSON, WKT and WKB functions return values or report SQL format and overflow errors.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task SqlDocumentFunctionsAcceptOrRejectMutations(CancellationToken token)
    {
        var database = new Database();
        var result = await MalformedInputHarness.ClassifyAsync(
            SqlDocumentMutations.Create(),
            input => MalformedInputHarness.DrainAsync(database.Current.QuerySql(Encoding.UTF8.GetString(input), token)),
            SqlDocumentMutations.Failures,
            token);

        await Assert.That(result.Failures).IsEmpty();
        await Assert.That(result.Accepted).IsGreaterThan(0);
        await Assert.That(result.Rejected).IsGreaterThan(0);
    }

    /// <summary>Checksum-valid but malformed legacy checkpoints, journals and backups report <see cref="InvalidDataException"/>.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task RecoveryRejectsMalformedJsonContent(CancellationToken token)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var seeds = await MalformedInputHarness.CreateDatabaseSeedsAsync(directory.FullName);
            var mutator = new BoundedMutator(RecoverySeed);
            var checkpoints = await RecoverAsync(directory, MutateLegacy(seeds, mutator), OpenCheckpointAsync, token);
            var journals = await RecoverAsync(directory, MutateJournal(seeds, mutator), (path, input) => OpenJournalAsync(seeds, path, input), token);
            var backups = await RecoverAsync(directory, MutateLegacy(seeds, mutator), RestoreAsync, token);

            await Assert.That(checkpoints.Failures).IsEmpty();
            await Assert.That(journals.Failures).IsEmpty();
            await Assert.That(backups.Failures).IsEmpty();
            await Assert.That(checkpoints.Rejected).IsGreaterThan(0);
            await Assert.That(journals.Rejected).IsGreaterThan(0);
            await Assert.That(backups.Rejected).IsGreaterThan(0);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Byte-level corruption of every checkpoint format reports <see cref="InvalidDataException"/>.</summary>
    /// <param name="token">The corpus timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(CorpusTimeout)]
    public async Task RecoveryRejectsCorruptCheckpointBytes(CancellationToken token)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var seeds = await MalformedInputHarness.CreateDatabaseSeedsAsync(directory.FullName);
            byte[][] images = [seeds.Legacy, seeds.Paged, seeds.Format3];
            var inputs = new BoundedMutator(CheckpointSeed).MutateEach(images, DatabaseCaseCount * images.Length);
            var opened = await RecoverAsync(directory, inputs, OpenCheckpointAsync, token);
            var pages = await MalformedInputHarness.ClassifyAsync(inputs, input => ReadFirstPageAsync(input, token), PageFailures, token);

            await Assert.That(opened.Failures).IsEmpty();
            await Assert.That(pages.Failures).IsEmpty();
            await Assert.That(opened.Rejected).IsGreaterThan(0);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Encodes text seeds as UTF-8.</summary>
    /// <param name="seeds">Text inputs.</param>
    /// <returns>Byte inputs.</returns>
    private static byte[][] Utf8(string[] seeds)
    {
        var result = new byte[seeds.Length][];
        for (var index = 0; index < seeds.Length; index++)
        {
            result[index] = Encoding.UTF8.GetBytes(seeds[index]);
        }

        return result;
    }

    /// <summary>Reads every Parquet row.</summary>
    /// <param name="input">File bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The completion task.</returns>
    private static async Task ReadParquetRowsAsync(byte[] input, CancellationToken token)
    {
        await using var stream = new MemoryStream(input);
        _ = await MalformedInputHarness.DrainAsync(Parquet.ReadAsync(stream, token));
    }

    /// <summary>Reads every Parquet footer view, including bloom filters.</summary>
    /// <param name="input">File bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The completion task.</returns>
    private static async Task ReadParquetMetadataAsync(byte[] input, CancellationToken token)
    {
        await using var stream = new MemoryStream(input);
        _ = await Parquet.ReadFileMetadataAsync(stream, token);
        _ = await Parquet.ReadColumnMetadataAsync(stream, token);
        _ = await Parquet.ReadKeyValueMetadataAsync(stream, token);
        _ = await Parquet.ReadBloomFiltersAsync(stream, BloomPath, token);
    }

    /// <summary>Reads every Arrow IPC row.</summary>
    /// <param name="input">Stream bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The completion task.</returns>
    private static async Task ReadArrowAsync(byte[] input, CancellationToken token)
    {
        await using var stream = new MemoryStream(input);
        _ = await MalformedInputHarness.DrainAsync(ArrowIpc.ReadStreamAsync(stream, token));
    }

    /// <summary>Reads every JSON line as an integer.</summary>
    /// <param name="input">Stream bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The completion task.</returns>
    private static async Task ReadJsonLinesAsync(byte[] input, CancellationToken token)
    {
        await using var stream = new MemoryStream(input);
        _ = await MalformedInputHarness.DrainAsync(JsonLines.ReadAsync(stream, JsonLinesTestContext.Default.Int32, MaxRecordBytes, token));
    }

    /// <summary>Reads header-keyed CSV records using the dialect implied by the input.</summary>
    /// <param name="input">CSV bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The completion task.</returns>
    private static async Task ReadCsvDictionariesAsync(byte[] input, CancellationToken token)
    {
        var options = Array.IndexOf(input, (byte)';') >= 0 ? new CsvOptions(';', '\'') : CsvOptions.Default;
        using var reader = new StringReader(Encoding.UTF8.GetString(input));
        _ = await MalformedInputHarness.DrainAsync(CsvDictionaries.ReadAsync(reader, options, token));
    }

    /// <summary>Queries CSV through SQL without conversions.</summary>
    /// <param name="input">CSV bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The completion task.</returns>
    private static async Task QueryCsvAsync(byte[] input, CancellationToken token)
    {
        using var reader = new StringReader(Encoding.UTF8.GetString(input));
        var rows = reader.QueryCsvAsync("SELECT * FROM read_csv('input')", CsvOptions.Default, new Dictionary<string, Func<string, object?>>(), token);
        _ = await MalformedInputHarness.DrainAsync(rows);
    }

    /// <summary>Reads the first checkpoint page payload.</summary>
    /// <param name="input">Checkpoint bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The completion task.</returns>
    private static async Task ReadFirstPageAsync(byte[] input, CancellationToken token)
    {
        await using var stream = new MemoryStream(input);
        _ = await DatabaseCheckpointPages.ReadAsync(stream, 0, token);
    }

    /// <summary>Creates checksum-valid mutations of the legacy checkpoint.</summary>
    /// <param name="seeds">Valid images.</param>
    /// <param name="mutator">Mutation source.</param>
    /// <returns>Mutated checkpoint images.</returns>
    private static byte[][] MutateLegacy(MalformedInputHarness.DatabaseSeeds seeds, BoundedMutator mutator)
    {
        var result = new byte[DatabaseCaseCount][];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = MalformedInputHarness.MutateFramedJson(mutator, seeds.Legacy);
        }

        return result;
    }

    /// <summary>Creates checksum-valid mutations of each journal segment, followed by the segment index byte.</summary>
    /// <param name="seeds">Valid images.</param>
    /// <param name="mutator">Mutation source.</param>
    /// <returns>Mutated segments, each suffixed by its index.</returns>
    private static byte[][] MutateJournal(MalformedInputHarness.DatabaseSeeds seeds, BoundedMutator mutator)
    {
        var result = new byte[DatabaseCaseCount][];
        for (var index = 0; index < result.Length; index++)
        {
            var target = index % seeds.Journal.Count;
            result[index] = [.. MalformedInputHarness.MutateFramedJson(mutator, seeds.Journal[target].Value), (byte)target];
        }

        return result;
    }

    /// <summary>Opens a checkpoint and republishes the recovered state.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="input">Checkpoint image.</param>
    /// <returns>The completion task.</returns>
    private static async Task OpenCheckpointAsync(string path, byte[] input)
    {
        await File.WriteAllBytesAsync(path, input);
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await database.CheckpointAsync(CancellationToken.None);
    }

    /// <summary>Replays a journal containing one mutated segment and republishes the recovered state.</summary>
    /// <param name="seeds">Valid images.</param>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="input">Mutated segment followed by its index.</param>
    /// <returns>The completion task.</returns>
    private static async Task OpenJournalAsync(MalformedInputHarness.DatabaseSeeds seeds, string path, byte[] input)
    {
        await File.WriteAllBytesAsync(path, seeds.Legacy);
        var journal = Directory.CreateDirectory($"{path}.wal");
        var target = input[^1];
        for (var index = 0; index < seeds.Journal.Count; index++)
        {
            var (name, image) = seeds.Journal[index];
            await File.WriteAllBytesAsync(Path.Combine(journal.FullName, name), index == target ? input[..^1] : image);
        }

        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await database.CheckpointAsync(CancellationToken.None);
    }

    /// <summary>Restores a backup image and reopens it.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="input">Backup image.</param>
    /// <returns>The completion task.</returns>
    private static async Task RestoreAsync(string path, byte[] input)
    {
        await using (var source = new MemoryStream(input))
        {
            await DatabaseRestore.RestoreAsync(source, path, new(), CancellationToken.None);
        }

        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
    }

    /// <summary>Runs each persisted image in its own database directory.</summary>
    /// <param name="root">Owned temporary root.</param>
    /// <param name="inputs">Persisted images.</param>
    /// <param name="recover">Recovery operation for one path.</param>
    /// <param name="token">Corpus timeout token.</param>
    /// <returns>The classified outcomes.</returns>
    private static Task<(int Accepted, int Rejected, List<string> Failures)> RecoverAsync(
        DirectoryInfo root,
        byte[][] inputs,
        Func<string, byte[], Task> recover,
        CancellationToken token)
    {
        var next = 0;
        return MalformedInputHarness.ClassifyAsync(
            inputs,
            async input =>
            {
                next++;
                var directory = root.CreateSubdirectory(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"case{next}"));
                try
                {
                    await recover(Path.Combine(directory.FullName, "database.dbrx"), input);
                }
                catch (InvalidOperationException exception) when (exception.Message.StartsWith(UnregisteredTable, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("A mutation named an unregistered typed table.", exception);
                }
                finally
                {
                    directory.Delete(recursive: true);
                }
            },
            RecoveryFailures,
            token);
    }
}
