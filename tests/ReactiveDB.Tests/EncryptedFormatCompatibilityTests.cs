// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks encrypted checkpoint format transitions with journal recovery.</summary>
public sealed class EncryptedFormatCompatibilityTests
{
    /// <summary>First row inserted after a checkpoint.</summary>
    private const int FirstLaterRow = 1000;

    /// <summary>Second row inserted after a checkpoint.</summary>
    private const int SecondLaterRow = FirstLaterRow + 1;

    /// <summary>Rows inserted across the two checkpoint generations.</summary>
    private const int LaterRows = 2;

    /// <summary>Every supported format can replace every other format without losing journal commits.</summary>
    /// <param name="first">Original checkpoint layout.</param>
    /// <param name="second">Replacement checkpoint layout.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)CheckpointLayout.Legacy, (int)CheckpointLayout.Legacy)]
    [Arguments((int)CheckpointLayout.Legacy, (int)CheckpointLayout.Paged)]
    [Arguments((int)CheckpointLayout.Legacy, (int)CheckpointLayout.Format3)]
    [Arguments((int)CheckpointLayout.Paged, (int)CheckpointLayout.Legacy)]
    [Arguments((int)CheckpointLayout.Paged, (int)CheckpointLayout.Paged)]
    [Arguments((int)CheckpointLayout.Paged, (int)CheckpointLayout.Format3)]
    [Arguments((int)CheckpointLayout.Format3, (int)CheckpointLayout.Legacy)]
    [Arguments((int)CheckpointLayout.Format3, (int)CheckpointLayout.Paged)]
    [Arguments((int)CheckpointLayout.Format3, (int)CheckpointLayout.Format3)]
    public async Task CheckpointTransitionsRecoverJournal(int first, int second)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        long version;
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
            await EncryptedFixture.CheckpointAsync(database, first);
            await EncryptedFixture.InsertAsync(database, FirstLaterRow);
        }

        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await Assert.That(await EncryptedFixture.CountAsync(database.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
            await EncryptedFixture.CheckpointAsync(database, second);
            await EncryptedFixture.InsertAsync(database, SecondLaterRow);
            version = database.Current.Version;
        }

        var checkpoint = await File.ReadAllBytesAsync(fixture.Database);
        await Assert.That(ProtectedHead.IsProtected(checkpoint)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(checkpoint.AsSpan(ProtectedHead.LayoutOffset))).IsEqualTo((ushort)second);
        await Assert.That(EncryptedFixture.Leaks(checkpoint)).IsFalse();
        var segments = Directory.GetFiles($"{fixture.Database}.wal", "*.wal");
        await Assert.That(segments.Length).IsEqualTo(1);
        var journal = await File.ReadAllBytesAsync(segments[0]);
        await Assert.That(EncryptedFixture.Leaks(journal)).IsFalse();

        await Assert.That(async () => await DatabaseFile.OpenAsync(fixture.Database, new(), CancellationToken.None)).Throws<DatabaseKeyException>();
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await Assert.That(database.Current.Version).IsEqualTo(version);
            await Assert.That(await EncryptedFixture.CountAsync(database.Current)).IsEqualTo(EncryptedFixture.SeededRows + LaterRows);
            await Assert.That(database.EncryptionStatus!.Value.RotationPending).IsFalse();
        }

        await Assert.That((await File.ReadAllBytesAsync(fixture.Database)).AsSpan().SequenceEqual(checkpoint)).IsTrue();
        await Assert.That((await File.ReadAllBytesAsync(segments[0])).AsSpan().SequenceEqual(journal)).IsTrue();
    }
}
