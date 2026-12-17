// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies caller-owned backup destinations.</summary>
public sealed class StreamBackupTests
{
    /// <summary>Validates arguments and preserves caller ownership.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValidatesAndWrites()
    {
        var snapshot = new Database().Current;
        await using var destination = new MemoryStream();
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(null!, destination, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(snapshot, (Stream)null!, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(snapshot, destination, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await using var readOnly = new MemoryStream([], false);
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(snapshot, readOnly, new(), CancellationToken.None)).Throws<ArgumentException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(snapshot, destination, new(), cancellation.Token)).Throws<OperationCanceledException>();
        await DatabaseBackup.WriteToStreamAsync(snapshot, destination, new(), CancellationToken.None);
        await Assert.That(destination.CanWrite).IsTrue();
        await Assert.That(destination.Length > 32).IsTrue();
    }

    /// <summary>Restores bytes written through a non-seekable destination and propagates output errors.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RestoresNonSeekableOutput()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;
        try
        {
            var schema = new DatabaseSchema();
            await using var source = await DatabaseFile.OpenAsync(Path.Combine(directory, "source"), schema, CancellationToken.None);
            _ = await source.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
            _ = await source.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
            await using var destination = new BackupDestination();
            await DatabaseBackup.WriteToStreamAsync(source.Current, destination, schema, CancellationToken.None);
            var path = Path.Combine(directory, "restored.dbrx");
            await File.WriteAllBytesAsync(path, destination.ToArray());
            await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That((await restored.Current.QuerySql("SELECT id FROM items", CancellationToken.None).SingleAsync())["id"]).IsEqualTo(1);
            await using var failure = new BackupDestination { FailWrites = true };
            await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(source.Current, failure, schema, CancellationToken.None)).Throws<IOException>();
            await Assert.That(failure.CanWrite).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Provides a non-seekable destination with optional output failure.</summary>
    private sealed class BackupDestination : MemoryStream
    {
        /// <summary>Gets or sets a value indicating whether writes fail.</summary>
        public bool FailWrites { get; set; }

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            FailWrites ? ValueTask.FromException(new IOException("Output failure.")) : base.WriteAsync(buffer, cancellationToken);
    }
}
