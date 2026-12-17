// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation at the last replay callback and between delta codecs.</summary>
public sealed class JournalReplayCancellationTests
{
    /// <summary>Registered table name.</summary>
    private const string TableName = "items";

    /// <summary>Second row identifier.</summary>
    private const int SecondKey = 2;

    /// <summary>Cancellation in the final key selector cannot return a recovered table.</summary>
    /// <param name="deleting">Whether the last callback removes a row.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FinalSelectorCancellationPreservesSnapshot(bool deleting)
    {
        using var cancellation = new CancellationTokenSource();
        var definition = new TableDefinition<int, int>(TableName, row =>
        {
            cancellation.Cancel();
            return row;
        });
        var previous = new Table<int, int>(definition);
        using var document = JsonDocument.Parse(deleting ? "[\"items\",1,[],[1]]" : "[\"items\",1,[1],[]]");
        var metadata = StorageJsonContext.Default.Int32Array;
        await Assert.That(() => TableJournal<int, int>.Apply(document.RootElement, previous, definition, metadata, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(previous.Version).IsEqualTo(0L);
        await Assert.That(previous.Current.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Cancelled decoding never invokes the following codec or key selector.</summary>
    /// <param name="cancelValue">Value whose decoder requests cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(SecondKey)]
    public async Task DecoderCancellationStopsReplay(int cancelValue)
    {
        using var cancellation = new CancellationTokenSource();
        var converter = new CancellationConverter(cancellation, cancelValue);
        var options = new JsonSerializerOptions { Converters = { converter } };
        var definition = new TableDefinition<int, int>(TableName, static row => throw new InvalidOperationException("Cancelled replay reached the key selector."));
        var previous = new Table<int, int>(definition);
        using var document = JsonDocument.Parse("[\"items\",1,[2],[1]]");
        var metadata = new StorageJsonContext(options).Int32Array;
        await Assert.That(() => TableJournal<int, int>.Apply(document.RootElement, previous, definition, metadata, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(converter.Reads).IsEqualTo(cancelValue);
        await Assert.That(previous.Current.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Cancellation during a delta codec preserves the existing durable checkpoint.</summary>
    /// <param name="cancelValue">Value whose encoder requests cancellation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(SecondKey)]
    public async Task EncoderCancellationPreservesCheckpoint(int cancelValue)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "encoding.dbrx");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var converter = new CancellationConverter(cancellation, cancelValue);
            var options = new JsonSerializerOptions { Converters = { converter } };
            var definition = new TableDefinition<int, int>(TableName, static row => row);
            var schema = new DatabaseSchema().Register(definition, new StorageJsonContext(options).Int32Array);
            await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            _ = await database.WriteAsync(
                async (transaction, token) =>
                {
                    _ = await transaction.Create(definition).InsertAsync([1], token);
                },
                CancellationToken.None);
            var bytes = await File.ReadAllBytesAsync(path);
            converter.CancelWrites = true;
            await Assert.That(async () => await database.WriteAsync(
                async (transaction, token) =>
                {
                    var table = transaction.Open(definition);
                    _ = await table.DeleteAsync(static row => true, token);
                    _ = await table.InsertAsync([SecondKey], token);
                },
                cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(converter.Writes).IsEqualTo(cancelValue == SecondKey ? 1 : SecondKey);
            await Assert.That(database.Current.Version).IsEqualTo(1L);
            await Assert.That(database.Current.Open(definition).Current.Rows[1]).IsEqualTo(1);
            await Assert.That((await File.ReadAllBytesAsync(path)).SequenceEqual(bytes)).IsTrue();
            await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal").Length).IsEqualTo(0);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Recovery cancellation releases ownership and leaves both durable files intact.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelledReplayCanReopenDurableCommit()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "replay.dbrx");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var armed = false;
            var definition = new TableDefinition<int, int>(TableName, row =>
            {
                if (armed)
                {
                    cancellation.Cancel();
                }

                return row;
            });
            var schema = new DatabaseSchema().Register(definition, StorageJsonContext.Default.Int32Array);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    (transaction, token) =>
                    {
                        _ = transaction.Create(definition);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None);
                _ = await database.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Open(definition).InsertAsync([1], token);
                    },
                    CancellationToken.None);
            }

            const int committedVersion = 2;
            var segment = Path.Combine($"{path}.wal", $"{committedVersion:D20}.wal");
            var checkpoint = await File.ReadAllBytesAsync(path);
            var journal = await File.ReadAllBytesAsync(segment);
            armed = true;
            await Assert.That(async () => await DatabaseFile.OpenAsync(path, schema, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That((await File.ReadAllBytesAsync(path)).SequenceEqual(checkpoint)).IsTrue();
            await Assert.That((await File.ReadAllBytesAsync(segment)).SequenceEqual(journal)).IsTrue();
            armed = false;
            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo((long)committedVersion);
            await Assert.That(reopened.Current.Open(definition).Current.Rows[1]).IsEqualTo(1);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Requests cancellation during deterministic row decoding.</summary>
    /// <param name="cancellation">Operation cancellation.</param>
    /// <param name="cancelValue">Decoded cancellation trigger.</param>
    private sealed class CancellationConverter(CancellationTokenSource cancellation, int cancelValue) : JsonConverter<int>
    {
        /// <summary>Gets the number of decoded rows.</summary>
        internal int Reads { get; private set; }

        /// <summary>Gets or sets whether encoders request cancellation.</summary>
        internal bool CancelWrites { get; set; }

        /// <summary>Gets the number of encoded rows after arming.</summary>
        internal int Writes { get; private set; }

        /// <inheritdoc/>
        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Reads++;
            var value = reader.GetInt32();
            if (value == cancelValue)
            {
                cancellation.Cancel();
            }

            return value;
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
        {
            if (CancelWrites)
            {
                Writes++;
                if (value == cancelValue)
                {
                    cancellation.Cancel();
                }
            }

            writer.WriteNumberValue(value);
        }
    }
}
