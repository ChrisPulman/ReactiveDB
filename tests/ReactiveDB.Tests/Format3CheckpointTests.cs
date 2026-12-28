// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

using static ReactiveDB.CheckpointPageChain;
using static ReactiveDB.CheckpointPageFile;

namespace ReactiveDB.Tests;

/// <summary>Validates opt-in generation 3 (<c>RDBRX003</c>) checkpoint files.</summary>
public sealed class Format3CheckpointTests
{
    /// <summary>Fixture commit sequence.</summary>
    private const long Sequence = 5;

    /// <summary>Filler length producing three overflow pages.</summary>
    private const int FillerLength = 40_000;

    /// <summary>Physical pages in the fixture: two superblocks and three data pages.</summary>
    private const ulong FixturePages = 5;

    /// <summary>Second data page.</summary>
    private const int SecondData = 3;

    /// <summary>Last data page.</summary>
    private const int LastData = 4;

    /// <summary>Divisor producing an unsupported size.</summary>
    private const int Half = 2;

    /// <summary>Bit shift placing a value in the reserved overflow prefix.</summary>
    private const int ReservedShift = 16;

    /// <summary>Database version after the checkpoint and one journal commit.</summary>
    private const long RecoveredVersion = 2;

    /// <summary>A newer root generation.</summary>
    private const ulong NewerGeneration = 2;

    /// <summary>Rows committed before the checkpoint, large enough to span several pages.</summary>
    private const int InitialRows = 20_000;

    /// <summary>Row committed after the checkpoint.</summary>
    private const int LaterRow = -1;

    /// <summary>Fixture commit identity.</summary>
    private static readonly Guid Commit = new("11111111-2222-3333-4444-555555555555");

    /// <summary>Persisted table definition.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Publishes, reopens, replays and replaces a generation 3 checkpoint.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CheckpointRecoversJournalAndRemainsOptIn()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "format3.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await database.CheckpointFormat3Async(CancellationToken.None);
                _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Create(Items).InsertAsync(Enumerable.Range(0, InitialRows), token), CancellationToken.None);
                await Assert.That(async () => await database.CheckpointFormat3Async(new(true))).Throws<OperationCanceledException>();
                await database.CheckpointFormat3Async(CancellationToken.None);
                _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Open(Items).InsertAsync([LaterRow], token), CancellationToken.None);
            }

            var image = await File.ReadAllBytesAsync(path);
            await Assert.That(IsFormat3(image.AsSpan(0, MajorOffset))).IsTrue();
            await Assert.That(image.Length % PageSize).IsEqualTo(0);
            await Assert.That(image.Length / PageSize).IsGreaterThan((int)FirstDataPage + 1);
            await Assert.That(Directory.GetFiles($"{path}.wal").Length).IsEqualTo(1);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await Assert.That(database.Current.Version).IsEqualTo(RecoveredVersion);
                await Assert.That(database.Current.Open(Items).Current.Rows.Count).IsEqualTo(InitialRows + 1);
                await Assert.That(database.Current.Open(Items).Current.Rows[LaterRow]).IsEqualTo(LaterRow);
            }

            await Assert.That((await File.ReadAllBytesAsync(path)).AsSpan().SequenceEqual(image)).IsTrue();
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await database.CheckpointAsync(CancellationToken.None);
            }

            await Assert.That(IsFormat3((await File.ReadAllBytesAsync(path)).AsSpan(0, MajorOffset))).IsFalse();
            await using var legacy = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(legacy.Current.Open(Items).Current.Rows.Count).IsEqualTo(InitialRows + 1);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Opens a generation 3 file through slot one when slot zero is torn or zeroed, and rejects an unsupported slot one.</summary>
    /// <param name="torn">Whether slot zero keeps damaged bytes rather than zeros.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OpenAsyncUsesSlotOneWhenSlotZeroIsInvalid(bool torn)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "slot.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await SeedAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
            }

            var image = await File.ReadAllBytesAsync(path);
            image.AsSpan(0, PageSize).CopyTo(image.AsSpan(PageSize));
            if (torn)
            {
                image.AsSpan(0, PageSize).Fill(0xA5);
            }
            else
            {
                image.AsSpan(0, PageSize).Clear();
            }

            await File.WriteAllBytesAsync(path, image);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await Assert.That(database.Current.Open(Items).Current.Rows.Count).IsEqualTo(InitialRows);
            }

            var imported = await Database.FromCheckpointAsync(image, schema, CancellationToken.None);
            await Assert.That(imported.Current.Open(Items).Current.Rows.Count).IsEqualTo(InitialRows);
            Write(image, 1, ReaderFeaturesOffset, CheckpointImageFeature | NewerGeneration);
            SignSuperblock(image, 1);
            await File.WriteAllBytesAsync(path, image);
            await Assert.That(async () => await DatabaseFile.OpenAsync(path, schema, CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(async () => await Database.FromCheckpointAsync(image, schema, CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Keeps legacy and <c>RDBPAGE1</c> dispatch, including a legacy payload containing the magic at slot one.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SlotOneProbePreservesOlderFormats()
    {
        var directory = Directory.CreateTempSubdirectory();
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            foreach (var paged in new[] { false, true })
            {
                var path = Path.Combine(directory.FullName, $"older{paged}.dbrx");
                await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
                {
                    await SeedAsync(database);
                    var checkpoint = paged ? database.CheckpointPagedAsync(CancellationToken.None) : database.CheckpointAsync(CancellationToken.None);
                    await checkpoint;
                }

                var bytes = await File.ReadAllBytesAsync(path);
                await Assert.That(bytes.Length).IsGreaterThan((int)FirstDataPage * PageSize);
                await Assert.That(IsFormat3(bytes.AsSpan(0, MajorOffset))).IsFalse();
                await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
                await Assert.That(reopened.Current.Open(Items).Current.Rows.Count).IsEqualTo(InitialRows);
            }

            const int digest = 32;
            var payload = new byte[((int)FixturePages * PageSize) - digest];
            payload.AsSpan().Fill((byte)'x');
            payload[0] = (byte)'"';
            payload[^1] = (byte)'"';
            "RDBRX003"u8.CopyTo(payload.AsSpan(PageSize - digest));
            var legacy = Path.Combine(directory.FullName, "magic.bin");
            await File.WriteAllBytesAsync(legacy, [.. SHA256.HashData(payload), .. payload]);
            using var document = await JournalFiles.ReadAsync(legacy, CancellationToken.None);
            await Assert.That(document.RootElement.GetString()!.Contains("RDBRX003", StringComparison.Ordinal)).IsTrue();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Round trips the codec, selects superblock slots and rejects empty images and cancellation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CodecSelectsValidSuperblock()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "codec.dbrx");
        try
        {
            var original = await FixtureAsync(path, Image(Commit, Sequence));
            await Assert.That((ulong)original.Length).IsEqualTo(FixturePages * PageSize);
            await Assert.That(await ReadsAsync(path, original)).IsTrue();
            var empty = Path.Combine(directory.FullName, "empty");
            await Assert.That(async () => await CheckpointPageFile.WriteAsync(empty, ReadOnlyMemory<byte>.Empty, Sequence, Commit, Commit, CancellationToken.None)).Throws<ArgumentException>();
            await using (var stream = File.OpenRead(path))
            {
                await Assert.That(async () => (await CheckpointPageFile.ReadAsync(stream, new(true))).Dispose()).Throws<OperationCanceledException>();
            }

            var newer = (byte[])original.Clone();
            original.AsSpan(0, PageSize).CopyTo(newer.AsSpan(PageSize));
            Write(newer, 1, GenerationOffset, NewerGeneration);
            SignSuperblock(newer, 1);
            newer[PageSize + SuperblockSize] = 1;
            SignSuperblock(newer, 1);
            await Assert.That(async () => await ReadsAsync(path, newer)).Throws<InvalidDataException>();
            newer[PageSize + SuperblockSize] = 0;
            SignSuperblock(newer, 1);
            await Assert.That(await ReadsAsync(path, newer)).IsTrue();
            newer[1] ^= 1;
            await Assert.That(await ReadsAsync(path, newer)).IsTrue();
            newer[1] ^= 1;
            newer[PageSize + SuperblockDigestOffset] ^= 1;
            await Assert.That(await ReadsAsync(path, newer)).IsTrue();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Rejects damaged files, unsupported features and invalid chains before using the image.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDamagedFiles()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "damage.dbrx");
        try
        {
            var original = await FixtureAsync(path, Image(Commit, Sequence));
            foreach (var damage in Damage())
            {
                var bytes = (byte[])original.Clone();
                damage(bytes);
                await Assert.That(async () => await ReadsAsync(path, bytes)).Throws<InvalidDataException>();
            }

            await Assert.That(async () => await ReadsAsync(path, original[..^1])).Throws<InvalidDataException>();
            await Assert.That(async () => await ReadsAsync(path, original[..((int)FirstDataPage * PageSize)])).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Rejects checkpoint images that disagree with their superblock or are malformed.</summary>
    /// <param name="json">Image JSON.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{}")]
    [Arguments("[1,5]")]
    [Arguments("[1,\"5\",\"11111111-2222-3333-4444-555555555555\"]")]
    [Arguments("[1,4,\"11111111-2222-3333-4444-555555555555\"]")]
    [Arguments("[1,5,1]")]
    [Arguments("[1,5,\"commit\"]")]
    [Arguments("[1,5,\"11111111-2222-3333-4444-555555555556\"]")]
    [Arguments("[")]
    public async Task RejectsMismatchedImage(string json)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "image.dbrx");
        try
        {
            var bytes = await FixtureAsync(path, Encoding.UTF8.GetBytes(json));
            await Assert.That(async () => await ReadsAsync(path, bytes)).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Builds independent damage cases; each re-signs where needed so only the targeted rule fails.</summary>
    /// <returns>Damage actions.</returns>
    private static IEnumerable<Action<byte[]>> Damage()
    {
        yield return static bytes => bytes[0] ^= 1;
        yield return static bytes => bytes[SuperblockSize] = 1;
        yield return static bytes => bytes.AsSpan(0, PageSize).CopyTo(bytes.AsSpan(PageSize));
        foreach (var (offset, value) in SuperblockFields())
        {
            yield return bytes =>
            {
                Write(bytes, 0, offset, value);
                SignSuperblock(bytes, 0);
            };
        }

        yield return static bytes =>
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(MajorOffset), ProtectedHead.MajorFormat + 1);
            SignSuperblock(bytes, 0);
        };
        yield return static bytes =>
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(PageSizeOffset), PageSize / Half);
            SignSuperblock(bytes, 0);
        };
        yield return static bytes =>
        {
            bytes[ReservedOffset] = 1;
            SignSuperblock(bytes, 0);
        };
        yield return static bytes =>
        {
            bytes[SuperblockSize] = 1;
            SignSuperblock(bytes, 0);
        };
        foreach (var damage in PageDamage())
        {
            yield return damage;
        }
    }

    /// <summary>Lists invalid superblock field values.</summary>
    /// <returns>Offset and value pairs.</returns>
    private static IEnumerable<(int Offset, ulong Value)> SuperblockFields()
    {
        yield return (ReaderFeaturesOffset, CheckpointImageFeature | NewerGeneration);
        yield return (WriterFeaturesOffset, CheckpointImageFeature | NewerGeneration);
        yield return (GenerationOffset, 0);
        yield return (SequenceOffset, 0);
        yield return (SequenceOffset, ulong.MaxValue);
        yield return (WalBoundaryOffset, Sequence + 1);
        yield return (CatalogOffset, 1);
        yield return (CatalogOffset, FixturePages);
        yield return (AllocationOffset, FirstDataPage);
        yield return (ReclamationOffset, FirstDataPage);
        yield return (PageCountOffset, FixturePages + 1);
    }

    /// <summary>Builds data page and chain damage cases.</summary>
    /// <returns>Damage actions.</returns>
    private static IEnumerable<Action<byte[]>> PageDamage()
    {
        yield return static bytes => bytes[(int)FirstDataPage * PageSize] ^= 1;
        yield return static bytes => bytes[((int)FirstDataPage * PageSize) + HeaderSize] ^= 1;
        foreach (var (page, offset, value) in PageFields())
        {
            yield return bytes =>
            {
                Write(bytes, page, offset, value);
                SignPage(bytes, page);
            };
        }

        foreach (var (page, offset, value) in HalfFields())
        {
            yield return bytes =>
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan((page * PageSize) + offset), value);
                SignPage(bytes, page);
            };
        }

        foreach (var (page, length) in Lengths())
        {
            yield return bytes =>
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((page * PageSize) + EncodedOffset), length);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((page * PageSize) + DecodedOffset), length);
                SignPage(bytes, page);
            };
        }

        yield return static bytes =>
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((SecondData * PageSize) + DecodedOffset), PayloadCapacity - 1);
            SignPage(bytes, SecondData);
        };
        yield return static bytes =>
        {
            const int page = LastData * PageSize;
            var encoded = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(page + EncodedOffset)) - 1;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(page + EncodedOffset), encoded);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(page + DecodedOffset), encoded);
            bytes[page + HeaderSize + (int)encoded] = 0;
            SignPage(bytes, LastData);
        };
        yield return static bytes =>
        {
            bytes[(LastData * PageSize) + PageSize - 1] = 1;
            SignPage(bytes, LastData);
        };
        yield return static bytes =>
        {
            bytes[((int)FirstDataPage * PageSize) + HeaderSize + ValueDigestOffset] ^= 1;
            SignPage(bytes, (int)FirstDataPage);
        };
    }

    /// <summary>Lists invalid eight-byte data page fields.</summary>
    /// <returns>Page, offset and value triples.</returns>
    private static IEnumerable<(int Page, int Offset, ulong Value)> PageFields()
    {
        const int first = (int)FirstDataPage;
        yield return (first, PageIdOffset, SecondData);
        yield return (first, IncarnationOffset, 0);
        yield return (first, CreatedOffset, 0);
        yield return (first, CreatedOffset, NewerGeneration);
        yield return (first, OwnerOffset, NewerGeneration);
        yield return (first, HeaderSize + ValueLengthOffset, 0);
        yield return (first, HeaderSize + ValueLengthOffset, (ulong)Array.MaxLength + 1);
        yield return (first, HeaderSize + ValueLengthOffset, 1);
        yield return (first, NextOffset, NullReference);
        yield return (SecondData, NextOffset, 1);
        yield return (SecondData, NextOffset, FixturePages);
        yield return (SecondData, NextOffset, FirstDataPage);
        yield return (LastData, NextOffset, FirstDataPage);
        yield return (SecondData, HeaderSize, OverflowValueVersion | (NewerGeneration << ReservedShift));
    }

    /// <summary>Lists invalid two-byte data page fields.</summary>
    /// <returns>Page, offset and value triples.</returns>
    private static IEnumerable<(int Page, int Offset, ushort Value)> HalfFields()
    {
        const int first = (int)FirstDataPage;
        yield return (first, KindOffset, OverflowValueKind + 1);
        yield return (first, FlagsOffset, 1);
        yield return (first, HeaderSizeOffset, HeaderSize / Half);
        yield return (first, HeaderSize, OverflowValueVersion + 1);
    }

    /// <summary>Lists invalid matching encoded and decoded lengths.</summary>
    /// <returns>Page and length pairs.</returns>
    private static IEnumerable<(int Page, uint Length)> Lengths()
    {
        yield return ((int)FirstDataPage, NextPrefix);
        yield return ((int)FirstDataPage, PayloadCapacity + 1);
    }

    /// <summary>Builds a checkpoint image header with filler spanning three pages.</summary>
    /// <param name="commit">Image commit identity.</param>
    /// <param name="sequence">Image commit sequence.</param>
    /// <returns>UTF-8 JSON.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] Image(Guid commit, long sequence) => Encoding.UTF8.GetBytes($"[\"ReactiveDB/Checkpoint2\",{sequence},\"{commit}\",\"{new string('x', FillerLength)}\"]");

    /// <summary>Inserts the initial rows.</summary>
    /// <param name="database">Open database.</param>
    /// <returns>Write completion.</returns>
    private static async Task SeedAsync(DatabaseFile database) =>
        _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Create(Items).InsertAsync(Enumerable.Range(0, InitialRows), token), CancellationToken.None);

    /// <summary>Writes a fixture and returns its bytes.</summary>
    /// <param name="path">Destination.</param>
    /// <param name="payload">Image bytes.</param>
    /// <returns>File bytes.</returns>
    private static async Task<byte[]> FixtureAsync(string path, byte[] payload)
    {
        File.Delete(path);
        await CheckpointPageFile.WriteAsync(path, payload, Sequence, Commit, Commit, CancellationToken.None);
        return await File.ReadAllBytesAsync(path);
    }

    /// <summary>Writes bytes and decodes them.</summary>
    /// <param name="path">Destination.</param>
    /// <param name="bytes">File bytes.</param>
    /// <returns>Whether the decoded image has the fixture commit.</returns>
    private static async Task<bool> ReadsAsync(string path, byte[] bytes)
    {
        await File.WriteAllBytesAsync(path, bytes);
        await using var stream = File.OpenRead(path);
        using var document = await CheckpointPageFile.ReadAsync(stream, CancellationToken.None);
        return document.RootElement[1].GetInt64() == Sequence && document.RootElement[2].GetGuid() == Commit;
    }

    /// <summary>Writes an eight-byte little-endian field.</summary>
    /// <param name="bytes">File bytes.</param>
    /// <param name="page">Page index.</param>
    /// <param name="offset">Field offset.</param>
    /// <param name="value">Field value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Write(byte[] bytes, int page, int offset, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan((page * PageSize) + offset), value);

    /// <summary>Recomputes a superblock digest.</summary>
    /// <param name="bytes">File bytes.</param>
    /// <param name="slot">Superblock slot.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SignSuperblock(byte[] bytes, int slot) => Sign(bytes.AsSpan(slot * PageSize, PageSize), SuperblockDigestOffset);

    /// <summary>Recomputes a data page digest.</summary>
    /// <param name="bytes">File bytes.</param>
    /// <param name="page">Page index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SignPage(byte[] bytes, int page) => Sign(bytes.AsSpan(page * PageSize, PageSize), PageDigestOffset);

    /// <summary>Recomputes a digest with its own bytes zeroed.</summary>
    /// <param name="page">Page bytes.</param>
    /// <param name="offset">Digest offset.</param>
    private static void Sign(Span<byte> page, int offset)
    {
        page.Slice(offset, SHA256.HashSizeInBytes).Clear();
        _ = SHA256.HashData(page, page.Slice(offset, SHA256.HashSizeInBytes));
    }
}
