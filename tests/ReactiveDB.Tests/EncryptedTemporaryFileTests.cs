// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Verifies that temporary files of protected databases hold no plaintext.</summary>
public sealed class EncryptedTemporaryFileTests
{
    /// <summary>Budget that is large enough for the direct tests.</summary>
    private const long Budget = 1_048_576;

    /// <summary>Largest direct block.</summary>
    private const int MaximumBlock = 4096;

    /// <summary>Marked block content.</summary>
    private static readonly byte[] Block = EncryptedFixture.MarkerBytes.ToArray();

    /// <summary>Writes, replays and seeks encrypted blocks while the file stays free of plaintext.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpillBlocksAreEncrypted()
    {
        using var resources = new SqlQueryResources(Budget, Budget, null, true);
        using var file = new SqlSpillFile(resources, MaximumBlock);
        file.WriteBlock(Block);
        file.WriteBlock(Block);
        await Assert.That(EncryptedFixture.Leaks(Content(file))).IsFalse();
        file.Rewind();
        await Assert.That(file.ReadBlock()!.AsSpan().SequenceEqual(Block)).IsTrue();
        await Assert.That(file.ReadBlock()!.AsSpan().SequenceEqual(Block)).IsTrue();
        await Assert.That(file.ReadBlock()).IsNull();
        await Assert.That(file.ReadFixedBlock(1, Block.Length, CancellationToken.None).AsSpan().SequenceEqual(Block)).IsTrue();

        using var plainResources = new SqlQueryResources(Budget, Budget);
        using var plain = new SqlSpillFile(plainResources, MaximumBlock);
        plain.WriteBlock(Block);
        await Assert.That(EncryptedFixture.Leaks(Content(plain))).IsTrue();
    }

    /// <summary>Rejects a changed block and two equal-sized blocks in the wrong order.</summary>
    /// <param name="exchange">Whether to exchange blocks instead of changing one byte.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ModifiedSpillBlocksAreRejected(bool exchange)
    {
        using var resources = new SqlQueryResources(Budget, Budget, null, true);
        using var file = new SqlSpillFile(resources, MaximumBlock);
        var start = (int)Stream(file).Position;
        file.WriteBlock(Block);
        file.WriteBlock(Block);
        var content = Content(file);
        var size = SqlSpillCipher.HeaderLength + Block.Length;
        var stream = Stream(file);
        stream.Position = start;
        if (exchange)
        {
            await stream.WriteAsync(content.AsMemory(start + size, size));
        }
        else
        {
            content[start + size - 1] ^= 1;
            await stream.WriteAsync(content.AsMemory(start, size));
        }

        file.Rewind();
        await Assert.That(() => file.ReadBlock()).Throws<InvalidDataException>();
    }

    /// <summary>Uses encrypted spill files for sorted queries of an encrypted database only.</summary>
    /// <param name="encrypted">Whether the database has a key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task QueriesSpillWithTheProtectionOfTheDatabase(bool encrypted)
    {
        const int rows = 6000;
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using var database = await EncryptedFixture.OpenAsync(fixture.Database, encrypted ? ring : null);
        await EncryptedFixture.SeedAsync(database);
        _ = await database.ExecuteSqlAsync($"INSERT INTO secrets SELECT i, '{EncryptedFixture.Marker}-' || i FROM range({rows}, {rows + rows}) t(i)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 262144", CancellationToken.None);
        using var account = database.Current.RandomState.Limits!.CreateAccount()!;
        await Assert.That(account.ProtectSpill).IsEqualTo(encrypted);
        using var scope = new SqlStatementLimits.AccountScope(account);
        var sorted = await database.Current.QuerySql("SELECT id, note FROM secrets ORDER BY note DESC, id", CancellationToken.None).ToArrayAsync();
        await Assert.That(sorted.Length).IsEqualTo(rows + EncryptedFixture.SeededRows);
        await Assert.That(sorted[^1]["id"]).IsEqualTo(0);
        await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
    }

    /// <summary>Protects temporary files of every catalog on a connection that includes an encrypted database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachmentsShareTemporaryProtection()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using var protectedFile = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await EncryptedFixture.SeedAsync(protectedFile);
        var primary = new Database();
        var second = new Database();
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("plain", second, false, CancellationToken.None);
        await Assert.That(second.Current.RandomState.ProtectTemporary).IsFalse();
        await connection.AttachAsync("vault", protectedFile, false, CancellationToken.None);
        await Assert.That(primary.Current.RandomState.ProtectTemporary).IsTrue();
        await Assert.That(second.Current.RandomState.ProtectTemporary).IsTrue();
        await Assert.That(primary.Current.RandomState.Encrypted).IsFalse();
    }

    /// <summary>Refuses an encrypted path in ATTACH, because SQL cannot carry a key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachingAnEncryptedPathNeedsTheHost()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
        }

        await using var connection = new DatabaseConnection(new Database(), fixture.Root);
        await Assert.That(async () => await connection.AttachAsync("vault", fixture.Database, true, CancellationToken.None)).Throws<DatabaseKeyException>();
    }

    /// <summary>Stages a remote export of protected data in memory instead of a local plaintext file.</summary>
    /// <param name="encrypted">Whether the database has a key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RemoteExportIsStagedInMemory(bool encrypted)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using var database = await EncryptedFixture.OpenAsync(fixture.Database, encrypted ? ring : null);
        await EncryptedFixture.SeedAsync(database);
        var remote = new RecordingRemote();
        database.FileTransferRoot = fixture.Root;
        database.RemoteFiles = remote;
        _ = await database.ExecuteSqlAsync("COPY secrets TO 's3://bucket/secrets.csv' (HEADER)", CancellationToken.None);
        await Assert.That(remote.InMemory).IsEqualTo(encrypted);
        await Assert.That(remote.Text).Contains(EncryptedFixture.Marker);
    }

    /// <summary>Reads the complete spill file through its exclusive handle.</summary>
    /// <param name="file">Open spill file.</param>
    /// <returns>Stored bytes.</returns>
    private static byte[] Content(SqlSpillFile file)
    {
        var stream = Stream(file);
        stream.Flush();
        var position = stream.Position;
        stream.Position = 0;
        var content = new byte[stream.Length];
        stream.ReadExactly(content);
        stream.Position = position;
        return content;
    }

    /// <summary>Accesses the exclusive file handle.</summary>
    /// <param name="file">Open spill file.</param>
    /// <returns>Live stream.</returns>
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_stream")]
    private static extern ref FileStream Stream(SqlSpillFile file);

    /// <summary>Remote target that records how its input was staged.</summary>
    private sealed class RecordingRemote : ISqlRemoteFileAccess
    {
        /// <inheritdoc/>
        public long MaxPublicationBytes => long.MaxValue;

        /// <summary>Gets a value indicating whether the staged content stayed in memory.</summary>
        internal bool InMemory { get; private set; }

        /// <summary>Gets the published text.</summary>
        internal string Text { get; private set; } = string.Empty;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask<ISqlRemoteFile> OpenAsync(string location, CancellationToken cancellationToken) => ValueTask.FromException<ISqlRemoteFile>(new NotSupportedException());

        /// <inheritdoc/>
        public async ValueTask PublishAsync(string location, Stream source, long length, CancellationToken cancellationToken)
        {
            InMemory = source is MemoryStream;
            using var reader = new StreamReader(source, leaveOpen: true);
            Text = await reader.ReadToEndAsync(cancellationToken);
        }
    }
}
