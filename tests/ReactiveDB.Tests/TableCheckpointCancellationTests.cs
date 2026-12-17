// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Deterministic cancellation between checkpoint callbacks.</summary>
public sealed class TableCheckpointCancellationTests
{
    /// <summary>Two row checkpoint size.</summary>
    private const int RowCount = 2;

    /// <summary>Custom array serialization contract.</summary>
    private static readonly StorageJsonContext CustomContext = new(new() { Converters = { new ArrayConverter() } });

    /// <summary>Reference preserving array serialization contract.</summary>
    private static readonly CheckpointReferenceContext References = new(new() { ReferenceHandler = ReferenceHandler.Preserve });

    /// <summary>Shared references across row boundaries retain the registered array contract.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReferenceContracts()
    {
        using var cancellation = new CancellationTokenSource();
        List<int> row = [1];
        var payload = new ArrayBufferWriter<byte>();
        await using (var writer = new Utf8JsonWriter(payload))
        {
            TableCheckpointCodec.Write(writer, [row, row], References.ListInt32Array, cancellation.Token);
        }

        using var document = JsonDocument.Parse(payload.WrittenMemory);
        var restored = TableCheckpointCodec.Read(document.RootElement, References.ListInt32Array, cancellation.Token)!;
        await Assert.That(ReferenceEquals(restored[0], restored[1])).IsTrue();
    }

    /// <summary>Cancellation in the final primary key callback cannot return a recovered snapshot.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FinalRecoverySelector()
    {
        using var cancellation = new CancellationTokenSource();
        var definition = new TableDefinition<int, int>("items", row =>
        {
            cancellation.Cancel();
            return row;
        });
        var schema = new DatabaseSchema().Register(definition, StorageJsonContext.Default.Int32Array);
        using var document = JsonDocument.Parse("[\"ReactiveDB/1\",1,[\"items\",1,[1]]]");
        await Assert.That(() => schema.Read(document.RootElement, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Cancellation in asynchronous row codecs preserves the destination.</summary>
    /// <param name="writing">Chooses encoding instead of decoding.</param>
    /// <param name="last">Whether cancellation occurs at the final callback.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(false, true)]
    public async Task StandaloneCodecCancellation(bool writing, bool last)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "table.json");
        try
        {
            using var cancellation = new CancellationTokenSource();
            var converter = new RowConverter(cancellation, last ? RowCount : 1);
            var metadata = new StorageJsonContext(new() { Converters = { converter } }).Int32Array;
            await File.WriteAllTextAsync(path, "[1,2]");
            var table = new Table<int, int>(static row => row);
            _ = await table.InsertAsync([1, RowCount]);
            await Assert.That(async () =>
            {
                if (writing)
                {
                    await TableStorage.SaveAsync(table, path, metadata, cancellation.Token);
                }
                else
                {
                    _ = await TableStorage.LoadAsync(path, static row => row, metadata, cancellation.Token);
                }
            }).Throws<OperationCanceledException>();
            await Assert.That(converter.Calls).IsEqualTo(RowCount);
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("[1,2]");
            await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp")).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Cancelled checkpoint recovery releases the lease for a clean reopen.</summary>
    /// <param name="writing">Chooses checkpoint encoding.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DatabaseCodecCancellation(bool writing)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "checkpoint.dbrx");
        try
        {
            var definition = new TableDefinition<int, int>("items", static row => row);
            var schema = new DatabaseSchema().Register(definition, StorageJsonContext.Default.Int32Array);
            await using (var seed = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await seed.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Create(definition).InsertAsync([1, RowCount], token);
                    },
                    CancellationToken.None);
            }

            var bytes = await File.ReadAllBytesAsync(path);
            using var cancellation = new CancellationTokenSource();
            var converter = new RowConverter(cancellation, 1);
            var cancelling = new DatabaseSchema().Register(definition, new StorageJsonContext(new() { Converters = { converter } }).Int32Array);
            if (writing)
            {
                await using var staged = await DatabaseFile.OpenCoreAsync(
                    Path.Combine(directory.FullName, "new.dbrx"),
                    cancelling,
                    static (_, _, _) => ValueTask.CompletedTask,
                    CancellationToken.None);
                await Assert.That(async () => await staged.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Create(definition).InsertAsync([1, RowCount], token);
                    },
                    cancellation.Token)).Throws<OperationCanceledException>();
                await Assert.That(staged.Current.Version).IsEqualTo(0L);
            }
            else
            {
                await Assert.That(async () => await DatabaseFile.OpenAsync(path, cancelling, cancellation.Token)).Throws<OperationCanceledException>();
            }

            await Assert.That(converter.Calls).IsEqualTo(1);
            await Assert.That((await File.ReadAllBytesAsync(path)).SequenceEqual(bytes)).IsTrue();
            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Open(definition).Current.Rows.Count).IsEqualTo(RowCount);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Empty scans observe cancellation and custom array codecs keep their contract.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EmptyAndCustomContracts()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var table = new Table<int, int>(static row => row);
        await Assert.That(() => TableStorage.CopyRows(table.Current, cancellation.Token)).Throws<OperationCanceledException>();
        var metadata = CustomContext.Int32Array;
        var payload = new ArrayBufferWriter<byte>();
        await using (var writer = new Utf8JsonWriter(payload))
        {
            TableCheckpointCodec.Write(writer, [1], metadata, CancellationToken.None);
        }

        using var custom = JsonDocument.Parse(payload.WrittenMemory);
        var values = TableCheckpointCodec.Read(custom.RootElement, metadata, CancellationToken.None);
        await Assert.That(values![0]).IsEqualTo(1);
        using var active = new CancellationTokenSource();
        using var empty = JsonDocument.Parse("[]");
        await Assert.That(TableCheckpointCodec.Read(empty.RootElement, StorageJsonContext.Default.Int32Array, active.Token)).IsEmpty();
        await using var emptyWriter = new Utf8JsonWriter(new ArrayBufferWriter<byte>());
        TableCheckpointCodec.Write(emptyWriter, Array.Empty<int>(), StorageJsonContext.Default.Int32Array, active.Token);
        using var invalid = JsonDocument.Parse("{}");
        await Assert.That(() => TableCheckpointCodec.Read(invalid.RootElement, StorageJsonContext.Default.Int32Array, active.Token)).Throws<JsonException>();
    }

    /// <summary>Invalid codec dependencies fail before attempting output.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidDependencies()
    {
        var metadata = StorageJsonContext.Default.Int32Array;
        var payload = new ArrayBufferWriter<byte>();
        await using var writer = new Utf8JsonWriter(payload);
        await Assert.That(() => TableCheckpointCodec.Write(null!, Array.Empty<int>(), metadata, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => TableCheckpointCodec.Write(writer, null!, metadata, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => TableCheckpointCodec.Write<int>(writer, [], null!, CancellationToken.None)).Throws<ArgumentNullException>();
        using var document = JsonDocument.Parse("[]");
        await Assert.That(() => TableCheckpointCodec.Read<int>(document.RootElement, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Cancels at a configured row callback.</summary>
    /// <param name="source">Cancellation source.</param>
    /// <param name="limit">Callback limit.</param>
    private sealed class RowConverter(CancellationTokenSource source, int limit) : JsonConverter<int>
    {
        /// <summary>Gets callback count.</summary>
        internal int Calls { get; private set; }

        /// <inheritdoc/>
        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            Tick();
            return reader.GetInt32();
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
        {
            Tick();
            writer.WriteNumberValue(value);
        }

        /// <summary>Requests cancellation at the deterministic boundary.</summary>
        private void Tick()
        {
            Calls++;
            if (Calls == limit)
            {
                source.Cancel();
            }
        }
    }

    /// <summary>Stores an array using a deliberately different JSON shape.</summary>
    private sealed class ArrayConverter : JsonConverter<int[]>
    {
        /// <inheritdoc/>
        public override int[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => [reader.GetInt32()];

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, int[] value, JsonSerializerOptions options) => writer.WriteNumberValue(value[0]);
    }
}
