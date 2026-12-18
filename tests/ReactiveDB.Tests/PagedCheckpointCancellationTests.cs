// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Active cancellation while staging or recovering page-framed checkpoints.</summary>
public sealed class PagedCheckpointCancellationTests
{
    /// <summary>Rows in the paged checkpoint.</summary>
    private const int CheckpointRows = 2;

    /// <summary>Row committed to the journal after the checkpoint.</summary>
    private const int JournalRow = 3;

    /// <summary>Rows visible after recovery.</summary>
    private const int RecoveredRows = CheckpointRows + 1;

    /// <summary>Registered table.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Cancellation while encoding a paged checkpoint preserves the image and journal.</summary>
    /// <param name="row">Encoder callback that requests cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(RecoveredRows)]
    public async Task EncodingCancellationPreservesFiles(int row)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "paged.dbrx");
        try
        {
            await SeedAsync(path);
            var before = Snapshot(directory);
            using var cancellation = new CancellationTokenSource();
            var converter = new CancellingConverter(cancellation, row, false);
            await using (var database = await DatabaseFile.OpenAsync(path, Schema(converter), CancellationToken.None))
            {
                await Assert.That(async () => await database.CheckpointPagedAsync(cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That(converter.Calls).IsEqualTo(row);
            }

            await AssertIntactAsync(directory, path, before);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancellation while decoding a paged image or replaying later commits releases the lease unchanged.</summary>
    /// <param name="row">Decoder callback that requests cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(CheckpointRows)]
    [Arguments(RecoveredRows)]
    public async Task RecoveryCancellationPreservesFiles(int row)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "paged.dbrx");
        try
        {
            await SeedAsync(path);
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

    /// <summary>Creates a paged checkpoint followed by one journal commit.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Completion.</returns>
    private static async Task SeedAsync(string path)
    {
        await using var database = await DatabaseFile.OpenAsync(path, Schema(null), CancellationToken.None);
        _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Create(Items).InsertAsync([1, CheckpointRows], token), CancellationToken.None);
        await database.CheckpointPagedAsync(CancellationToken.None);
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

        await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
        await Assert.That(CheckpointPages.IsPaged(after[Path.GetFileName(path)].AsSpan(0, CheckpointPages.VersionOffset))).IsTrue();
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
}
