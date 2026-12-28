// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Mutates, truncates and exchanges parts of encrypted files.</summary>
public sealed class EncryptedTamperingTests
{
    /// <summary>Distance between mutated ciphertext bytes.</summary>
    private const int Stride = 397;

    /// <summary>Row added after a checkpoint.</summary>
    private const int LaterRow = 1000;

    /// <summary>Rejects a change of every authenticated head byte, with and without a repaired checksum.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryHeadByteIsProtected()
    {
        using var ring = EncryptedFixture.Ring();
        var original = await ImageAsync(ring);
        for (var offset = 0; offset < ProtectedHead.FieldsSize; offset++)
        {
            await RejectAsync(Mutate(original, offset, 1, false), ring);
            await RejectAsync(Mutate(original, offset, 1, true), ring);
        }

        for (var offset = ProtectedHead.FieldsSize; offset < ProtectedHead.JournalSize; offset++)
        {
            await RejectAsync(Mutate(original, offset, 1, false), ring);
        }
    }

    /// <summary>Rejects a change of every envelope byte and of its padding, even with a repaired checksum.</summary>
    /// <param name="mask">Changed bits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(0x80)]
    public async Task EveryEnvelopeByteIsProtected(int mask)
    {
        using var ring = EncryptedFixture.Ring();
        var original = await ImageAsync(ring);
        var envelope = ProtectedEnvelope.Read(original.AsSpan(ProtectedHead.JournalSize, CheckpointPageFile.PageSize - ProtectedHead.JournalSize), out var keyId);
        await Assert.That(keyId).IsEqualTo(EncryptedFixture.FirstKey);
        for (var offset = 0; offset <= envelope.Length; offset++)
        {
            await RejectAsync(Mutate(original, ProtectedHead.JournalSize + offset, (byte)mask, true), ring);
        }

        await RejectAsync(Mutate(original, CheckpointPageFile.PageSize - 1, (byte)mask, true), ring);
    }

    /// <summary>Rejects counts and lengths outside the envelope format before a key is used.</summary>
    /// <param name="offset">Envelope field.</param>
    /// <param name="value">Invalid value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ProtectedEnvelope.CountOffset, 0)]
    [Arguments(ProtectedEnvelope.CountOffset, 3)]
    [Arguments(ProtectedEnvelope.KeyIdLengthOffset, 0)]
    [Arguments(ProtectedEnvelope.KeyIdLengthOffset, 257)]
    public async Task EnvelopeLimitsAreChecked(int offset, int value)
    {
        using var ring = EncryptedFixture.Ring();
        var image = await ImageAsync(ring);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(ProtectedHead.JournalSize + offset), (ushort)value);
        Resign(image);
        await Assert.That(async () => await Database.FromCheckpointAsync(image, new(), ring, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid lengths and generations in a head with a valid checksum.</summary>
    /// <param name="offset">Head field.</param>
    /// <param name="value">Invalid value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ProtectedHead.LengthOffset, long.MaxValue)]
    [Arguments(ProtectedHead.LengthOffset, 1L)]
    [Arguments(CheckpointPageFile.GenerationOffset, 0L)]
    public async Task HeadLimitsAreChecked(int offset, long value)
    {
        using var ring = EncryptedFixture.Ring();
        var image = await ImageAsync(ring);
        BinaryPrimitives.WriteInt64LittleEndian(image.AsSpan(offset), value);
        Resign(image);
        await Assert.That(async () => await Database.FromCheckpointAsync(image, new(), ring, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects changes in each field of the first and last page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryPageFieldIsAuthenticated()
    {
        using var ring = EncryptedFixture.Ring();
        var original = await ImageAsync(ring);
        foreach (var start in new[] { CheckpointPageFile.PageSize, original.Length - CheckpointPageFile.PageSize })
        {
            for (var offset = 0; offset < CheckpointPageFile.PageSize; offset += offset < ProtectedCipher.NonceSize ? 1 : Stride)
            {
                await RejectAsync(Mutate(original, start + offset, 1, false), ring);
            }

            for (var offset = 1; offset <= ProtectedCipher.TagSize; offset++)
            {
                await RejectAsync(Mutate(original, start + CheckpointPageFile.PageSize - offset, 1, false), ring);
            }
        }
    }

    /// <summary>Rejects truncated tags, missing pages and appended bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LengthChangesAreRejected()
    {
        using var ring = EncryptedFixture.Ring();
        var original = await ImageAsync(ring);
        for (var removed = 1; removed <= ProtectedCipher.TagSize; removed++)
        {
            await RejectAsync(original[..^removed], ring);
        }

        await RejectAsync(original[..^CheckpointPageFile.PageSize], ring);
        await RejectAsync(original[..CheckpointPageFile.PageSize], ring);
        await RejectAsync(original[..ProtectedHead.JournalSize], ring);
        await RejectAsync([.. original, 0], ring);
    }

    /// <summary>Rejects pages and heads that move inside a file, between generations or between databases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PagesCannotMove()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var older = Path.Combine(fixture.Root, "older.dbrx");
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
            await database.CheckpointAsync(CancellationToken.None);
            File.Copy(fixture.Database, older);
            await database.CheckpointAsync(CancellationToken.None);
        }

        var current = await File.ReadAllBytesAsync(fixture.Database);
        var previous = await File.ReadAllBytesAsync(older);
        var foreign = await ImageAsync(ring);
        await Assert.That(previous.Length).IsEqualTo(current.Length);
        await Assert.That(foreign.Length).IsEqualTo(current.Length);
        await RejectAsync(Exchange(current, current, 1, CheckpointPageFile.PageSize + CheckpointPageFile.PageSize), ring);
        foreach (var donor in new[] { previous, foreign })
        {
            for (var page = 0; page < current.Length / CheckpointPageFile.PageSize; page++)
            {
                await RejectAsync(Exchange(current, donor, page, page * CheckpointPageFile.PageSize), ring);
            }
        }

        // The envelope of another database does not open, although it was sealed with the same wrapping key.
        foreign.AsSpan(ProtectedHead.JournalSize, CheckpointPageFile.PageSize - ProtectedHead.JournalSize).CopyTo(current.AsSpan(ProtectedHead.JournalSize));
        Resign(current);
        await RejectAsync(current, ring);
    }

    /// <summary>Rejects journal segments that are renumbered, foreign, plaintext, truncated or sealed with a replaced key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JournalSegmentsCannotMove()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var other = Path.Combine(fixture.Root, "other.dbrx");
        var plain = Path.Combine(fixture.Root, "plain.dbrx");
        await CreateJournalAsync(fixture.Database, ring);
        await CreateJournalAsync(other, ring);
        await CreateJournalAsync(plain, null);
        const long last = 4;
        var target = JournalFiles.Destination(fixture.Database, last);
        var valid = await File.ReadAllBytesAsync(target);
        const long earlier = 3;
        await RejectSegmentAsync(fixture.Database, ring, target, await File.ReadAllBytesAsync(JournalFiles.Destination(fixture.Database, earlier)));
        await RejectSegmentAsync(fixture.Database, ring, target, await File.ReadAllBytesAsync(JournalFiles.Destination(other, last)));
        await RejectSegmentAsync(fixture.Database, ring, target, await File.ReadAllBytesAsync(JournalFiles.Destination(plain, last)));
        await RejectSegmentAsync(fixture.Database, ring, target, valid[..^1]);
        await RejectSegmentAsync(fixture.Database, ring, target, valid[..ProtectedHead.FieldsSize]);
        var changed = (byte[])valid.Clone();
        changed[^1] ^= 1;
        await RejectSegmentAsync(fixture.Database, ring, target, changed);

        await File.WriteAllBytesAsync(target, valid);
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await Assert.That(await EncryptedFixture.CountAsync(database.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
        }

        // Rewrite the content at the previous commit with a new data key, then offer the segment of the replaced key.
        File.Delete(target);
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await database.RotateDataKeyAsync(CancellationToken.None);
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await RejectSegmentAsync(fixture.Database, ring, target, valid);
    }

    /// <summary>Rejects content that no encrypted file can hold.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedContentIsRefused()
    {
        using var ring = EncryptedFixture.Ring();
        using var protection = await DatabaseProtection.CreateAsync(ring, CancellationToken.None);
        await Assert.That(() => ProtectedHead.Create(ProtectedRole.Checkpoint, Guid.NewGuid(), 1, long.MaxValue, CheckpointLayout.Legacy, protection.Keys)).Throws<IOException>();
    }

    /// <summary>Creates an encrypted image in memory.</summary>
    /// <param name="ring">Host keys.</param>
    /// <returns>Complete encrypted checkpoint.</returns>
    private static async Task<byte[]> ImageAsync(DatabaseKeyRing ring)
    {
        using var fixture = new EncryptedFixture();
        await using var database = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await EncryptedFixture.SeedAsync(database);
        await using var stream = new MemoryStream();
        await DatabaseBackup.WriteToStreamAsync(database.Current, stream, new(), ring, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Creates a checkpoint with journal segments up to version four.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="provider">Host keys, or null.</param>
    /// <returns>Completion.</returns>
    private static async Task CreateJournalAsync(string path, IDatabaseKeyProvider? provider)
    {
        await using var database = await EncryptedFixture.OpenAsync(path, provider);
        await EncryptedFixture.SeedAsync(database);
        await EncryptedFixture.InsertAsync(database, LaterRow);
    }

    /// <summary>Changes one byte in a copy.</summary>
    /// <param name="original">Valid image.</param>
    /// <param name="offset">Changed byte.</param>
    /// <param name="mask">Changed bits.</param>
    /// <param name="resign">Whether to repair the unkeyed checksum.</param>
    /// <returns>Mutated image.</returns>
    private static byte[] Mutate(byte[] original, int offset, byte mask, bool resign)
    {
        var image = (byte[])original.Clone();
        image[offset] ^= mask;
        if (resign)
        {
            Resign(image);
        }

        return image;
    }

    /// <summary>Repairs the unkeyed checksum of a head, as an attacker could.</summary>
    /// <param name="image">Encrypted image.</param>
    private static void Resign(byte[] image)
    {
        var head = image.AsSpan(0, CheckpointPageFile.PageSize);
        var digest = head.Slice(ProtectedHead.FieldsSize, SHA256.HashSizeInBytes);
        digest.Clear();
        _ = SHA256.HashData(head, digest);
    }

    /// <summary>Copies one page of a donor to a position in a copy of an image.</summary>
    /// <param name="target">Valid image.</param>
    /// <param name="donor">Source image.</param>
    /// <param name="page">Physical page of the donor.</param>
    /// <param name="offset">Destination byte offset.</param>
    /// <returns>Mixed image.</returns>
    private static byte[] Exchange(byte[] target, byte[] donor, int page, int offset)
    {
        var image = (byte[])target.Clone();
        donor.AsSpan(page * CheckpointPageFile.PageSize, CheckpointPageFile.PageSize).CopyTo(image.AsSpan(offset));
        return image;
    }

    /// <summary>Checks that an image is rejected with an error that reveals nothing.</summary>
    /// <param name="image">Invalid image.</param>
    /// <param name="ring">Correct keys.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(byte[] image, DatabaseKeyRing ring)
    {
        Exception? failure = null;
        try
        {
            _ = await Database.FromCheckpointAsync(image, new(), ring, CancellationToken.None);
        }
        catch (Exception error)
        {
            failure = error;
        }

        await Assert.That(failure is DatabaseKeyException or InvalidDataException).IsTrue();
        await Assert.That(EncryptedFixture.Leaks(Encoding.UTF8.GetBytes($"{failure}"))).IsFalse();
    }

    /// <summary>Checks that recovery rejects a replaced segment.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="ring">Correct keys.</param>
    /// <param name="segment">Replaced file.</param>
    /// <param name="content">Offered content.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectSegmentAsync(string path, DatabaseKeyRing ring, string segment, byte[] content)
    {
        await File.WriteAllBytesAsync(segment, content);
        await Assert.That(async () => await EncryptedFixture.OpenAsync(path, ring)).Throws<InvalidDataException>();
    }
}
