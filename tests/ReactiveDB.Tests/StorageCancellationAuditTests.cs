// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Active cancellation for storage surfaces that previously had only pre-cancelled coverage (R10).</summary>
public sealed class StorageCancellationAuditTests
{
    /// <summary>Rows in the checkpoint.</summary>
    private const int CheckpointRows = 2;

    /// <summary>Row committed to the journal after the checkpoint.</summary>
    private const int JournalRow = 3;

    /// <summary>Rows visible after recovery.</summary>
    private const int RecoveredRows = CheckpointRows + 1;

    /// <summary>Rows large enough to span several checkpoint pages.</summary>
    private const int PagedRows = 4096;

    /// <summary>Rows written by Parquet scenarios before cancellation.</summary>
    private const int ParquetPrefix = 4;

    /// <summary>Reads requested when cancellation is observed on the second read.</summary>
    private const int ValidatingReads = 2;

    /// <summary>Staging file pattern.</summary>
    private const string Staging = "*.tmp";

    /// <summary>Registered table.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Cancellation while encoding a generation 3 checkpoint preserves the image and journal.</summary>
    /// <param name="row">Encoder callback that requests cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(RecoveredRows)]
    public async Task Format3EncodingCancellationPreservesFiles(int row)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "format3.dbrx");
        try
        {
            await SeedFormat3Async(path);
            var before = Snapshot(directory);
            using var cancellation = new CancellationTokenSource();
            var converter = new CancellingConverter(cancellation, row, false);
            await using (var database = await DatabaseFile.OpenAsync(path, Schema(converter), CancellationToken.None))
            {
                await Assert.That(async () => await database.CheckpointFormat3Async(cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That(converter.Calls).IsEqualTo(row);
            }

            await AssertIntactAsync(directory, path, before);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation while decoding a generation 3 image or replaying its journal releases the lease unchanged.</summary>
    /// <param name="row">Decoder callback that requests cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(CheckpointRows)]
    [Arguments(RecoveredRows)]
    public async Task Format3RecoveryCancellationPreservesFiles(int row)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "format3.dbrx");
        try
        {
            await SeedFormat3Async(path);
            var before = Snapshot(directory);
            using var cancellation = new CancellationTokenSource();
            var converter = new CancellingConverter(cancellation, row, true);
            await Assert.That(async () => await DatabaseFile.OpenAsync(path, Schema(converter), cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(converter.Calls).IsEqualTo(row);
            await AssertIntactAsync(directory, path, before);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation while an integrity check decodes the checkpoint or replays the journal changes no files.</summary>
    /// <param name="row">Decoder callback that requests cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(RecoveredRows)]
    public async Task IntegrityCancellationPreservesFiles(int row)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "integrity.dbrx");
        try
        {
            await SeedFormat3Async(path);
            var before = Snapshot(directory);
            using var cancellation = new CancellationTokenSource();
            var converter = new CancellingConverter(cancellation, row, true);
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(path, Schema(converter), cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(converter.Calls).IsEqualTo(row);
            await AssertIntactAsync(directory, path, before);
            var verified = await DatabaseIntegrity.CheckAsync(path, Schema(null), CancellationToken.None);
            await Assert.That(verified.Open(Items).Current.Rows.Count).IsEqualTo(RecoveredRows);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation while transferring or validating a restore leaves no destination or staging file.</summary>
    /// <param name="validating">Whether to cancel while decoding rather than while reading the source stream.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RestoreCancellationPublishesNothing(bool validating)
    {
        var directory = Directory.CreateTempSubdirectory();
        var source = Path.Combine(directory.FullName, "source.dbrx");
        var destination = Path.Combine(directory.FullName, "restored.dbrx");
        try
        {
            await SeedFormat3Async(source);
            await using var backup = new MemoryStream();
            await using (var database = await DatabaseFile.OpenAsync(source, Schema(null), CancellationToken.None))
            {
                await DatabaseBackup.WriteToStreamAsync(database.Current, backup, Schema(null), CancellationToken.None);
            }

            using var cancellation = new CancellationTokenSource();
            var converter = new CancellingConverter(cancellation, 1, validating);
            backup.Position = 0;
            await using (var reader = new CancellingStream(backup, validating ? null : cancellation))
            {
                await Assert.That(async () => await DatabaseRestore.RestoreAsync(reader, destination, Schema(converter), cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That(reader.Reads).IsEqualTo(validating ? ValidatingReads : 1);
            }

            await Assert.That(File.Exists(destination)).IsFalse();
            await Assert.That(Directory.GetFiles(directory.FullName, Staging)).IsEmpty();
            backup.Position = 0;
            await DatabaseRestore.RestoreAsync(backup, destination, Schema(null), CancellationToken.None);
            await using var restored = await DatabaseFile.OpenAsync(destination, Schema(null), CancellationToken.None);
            await Assert.That(restored.Current.Open(Items).Current.Rows.Count).IsEqualTo(RecoveredRows);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation while deserializing a table snapshot returns no table and leaves the file reusable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TableLoadCancellationIsObserved()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "table.json");
        try
        {
            var table = new Table<int, int>(static row => row);
            _ = await table.InsertAsync([1, CheckpointRows, JournalRow], CancellationToken.None);
            await TableStorage.SaveAsync(table, path, StorageJsonContext.Default.Int32Array, CancellationToken.None);
            using var cancellation = new CancellationTokenSource();
            var converter = new CancellingConverter(cancellation, CheckpointRows, true);
            var metadata = new StorageJsonContext(new() { Converters = { converter } }).Int32Array;
            await Assert.That(async () => await TableStorage.LoadAsync(path, static row => row, metadata, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(converter.Calls).IsGreaterThanOrEqualTo(CheckpointRows);
            var loaded = await TableStorage.LoadAsync(path, static row => row, StorageJsonContext.Default.Int32Array, CancellationToken.None);
            await Assert.That(loaded.Current.Rows.Count).IsEqualTo(RecoveredRows);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation between the first and requested page reads of a paged checkpoint is observed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CheckpointPageReadCancellationIsObserved()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "pages.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, Schema(null), CancellationToken.None))
            {
                _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Create(Items).InsertAsync(Enumerable.Range(0, PagedRows), token), CancellationToken.None);
                await database.CheckpointPagedAsync(CancellationToken.None);
            }

            await using var image = new MemoryStream(await File.ReadAllBytesAsync(path));
            using var cancellation = new CancellationTokenSource();
            await using var reader = new CancellingStream(image, cancellation);
            await Assert.That(async () => await DatabaseCheckpointPages.ReadAsync(reader, 1, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(reader.Reads).IsEqualTo(ValidatingReads);
            var page = await DatabaseCheckpointPages.ReadAsync(image, 1, CancellationToken.None);
            await Assert.That(page.Length).IsGreaterThan(0);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancelling while Parquet rows are encoded stops the writer, and atomic export publishes nothing.</summary>
    /// <param name="export">Whether to use atomic file export rather than a caller-owned stream.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ParquetWriteCancellationIsObserved(bool export)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "rows.parquet");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var schema = new Dictionary<string, Type>(StringComparer.Ordinal) { ["id"] = typeof(int) };
            var produced = new StrongBox<int>();
            var rows = ParquetRows(cancellation, produced);
            await using var output = new MemoryStream();
            await Assert.That(async () => _ = export
                ? await Parquet.ExportAsync(rows, schema, path, cancellation.Token)
                : await Parquet.WriteAsync(rows, schema, output, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(produced.Value).IsEqualTo(ParquetPrefix);
            await Assert.That(File.Exists(path)).IsFalse();
            await Assert.That(Directory.GetFiles(directory.FullName, Staging)).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Yields rows and requests cancellation at the prefix without observing it, so only the writer can stop.</summary>
    /// <param name="cancellation">Cancellation source.</param>
    /// <param name="produced">Rows produced.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ParquetRows(CancellationTokenSource cancellation, StrongBox<int> produced)
    {
        for (var id = 0; id < PagedRows; id++)
        {
            await Task.CompletedTask;
            produced.Value++;
            if (produced.Value == ParquetPrefix)
            {
                await cancellation.CancelAsync();
            }

            yield return new Dictionary<string, object?>(StringComparer.Ordinal) { ["id"] = id };
        }
    }

    /// <summary>Creates a generation 3 checkpoint followed by one journal commit.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Completion.</returns>
    private static async Task SeedFormat3Async(string path)
    {
        await using var database = await DatabaseFile.OpenAsync(path, Schema(null), CancellationToken.None);
        _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Create(Items).InsertAsync([1, CheckpointRows], token), CancellationToken.None);
        await database.CheckpointFormat3Async(CancellationToken.None);
        _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Open(Items).InsertAsync([JournalRow], token), CancellationToken.None);
    }

    /// <summary>Checks unchanged bytes, absent staging files and a clean reopen.</summary>
    /// <param name="directory">Database directory.</param>
    /// <param name="path">Database path.</param>
    /// <param name="before">Files captured before cancellation.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertIntactAsync(DirectoryInfo directory, string path, Dictionary<string, byte[]> before)
    {
        var after = Snapshot(directory);
        await Assert.That(after.Count).IsEqualTo(before.Count);
        foreach (var (name, bytes) in before)
        {
            await Assert.That(after[name].AsSpan().SequenceEqual(bytes)).IsTrue();
        }

        await Assert.That(Directory.GetFiles(directory.FullName, Staging, SearchOption.AllDirectories)).IsEmpty();
        await using var reopened = await DatabaseFile.OpenAsync(path, Schema(null), CancellationToken.None);
        await Assert.That(reopened.Current.Open(Items).Current.Rows.Count).IsEqualTo(RecoveredRows);
    }

    /// <summary>Captures persisted files except the lease marker.</summary>
    /// <param name="directory">Database directory.</param>
    /// <returns>Bytes by relative path.</returns>
    private static Dictionary<string, byte[]> Snapshot(DirectoryInfo directory)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (file.Extension != ".lock")
            {
                files.Add(Path.GetRelativePath(directory.FullName, file.FullName), File.ReadAllBytes(file.FullName));
            }
        }

        return files;
    }

    /// <summary>Creates the schema with an optional cancelling row codec.</summary>
    /// <param name="converter">Row converter.</param>
    /// <returns>Schema.</returns>
    private static DatabaseSchema Schema(CancellingConverter? converter)
    {
        var metadata = converter is null ? StorageJsonContext.Default.Int32Array : new StorageJsonContext(new() { Converters = { converter } }).Int32Array;
        return new DatabaseSchema().Register(Items, metadata);
    }

    /// <summary>Requests cancellation at one encoder or decoder callback.</summary>
    /// <param name="source">Cancellation source.</param>
    /// <param name="limit">Callback that cancels.</param>
    /// <param name="reading">Whether decoder callbacks are counted.</param>
    private sealed class CancellingConverter(CancellationTokenSource source, int limit, bool reading) : JsonConverter<int>
    {
        /// <summary>Gets counted callbacks.</summary>
        internal int Calls { get; private set; }

        /// <inheritdoc/>
        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Tick(reading);
            return reader.GetInt32();
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
        {
            Tick(!reading);
            writer.WriteNumberValue(value);
        }

        /// <summary>Counts the selected direction and cancels at the limit.</summary>
        /// <param name="counted">Whether this callback is counted.</param>
        private void Tick(bool counted)
        {
            if (!counted)
            {
                return;
            }

            Calls++;
            if (Calls == limit)
            {
                source.Cancel();
            }
        }
    }

    /// <summary>Delegates reads to an inner stream and optionally requests cancellation after the first read completes.</summary>
    /// <param name="inner">Caller-owned source.</param>
    /// <param name="cancellation">Cancellation requested after the first read, or null.</param>
    private sealed class CancellingStream(Stream inner, CancellationTokenSource? cancellation) : Stream
    {
        /// <inheritdoc/>
        public override bool CanRead => true;

        /// <inheritdoc/>
        public override bool CanSeek => inner.CanSeek;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length => inner.Length;

        /// <inheritdoc/>
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        /// <summary>Gets the number of asynchronous reads requested.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Reads++;
            var count = await inner.ReadAsync(buffer, cancellationToken);
            if (cancellation is not null)
            {
                await cancellation.CancelAsync();
            }

            return count;
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
