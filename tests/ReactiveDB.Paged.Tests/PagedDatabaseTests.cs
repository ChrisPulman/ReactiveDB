// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using ReactiveDB.Paged;

namespace ReactiveDB.Paged.Tests;

/// <summary>Checks persisted pages, bounded reads, immutable snapshots, and append rollback.</summary>
public sealed class PagedDatabaseTests
{
    /// <summary>Two-column test schema.</summary>
    private const int Columns = 2;

    /// <summary>Bounded resident page budget.</summary>
    private const long CacheBytes = 65_536;

    /// <summary>Rows exceeding several cache budgets.</summary>
    private const int LargeRowCount = 20_000;

    /// <summary>Offset beyond both manifest slots.</summary>
    private const long FirstPageOffset = 32_768;

    /// <summary>One fixed-size manifest slot.</summary>
    private const int ManifestSize = 16_384;

    /// <summary>Byte offset of the manifest generation.</summary>
    private const int GenerationOffset = 8;

    /// <summary>Byte offset of the schema width.</summary>
    private const int WidthOffset = 16;

    /// <summary>First unsupported schema width.</summary>
    private const int InvalidColumns = 65;

    /// <summary>Byte offset of the manifest row count.</summary>
    private const int CountOffset = 24;

    /// <summary>Byte offset of the exclusive page boundary.</summary>
    private const int EndOffset = 32;

    /// <summary>Application table function identifier.</summary>
    private const string FunctionName = "app_paged";

    /// <summary>SQL payload column identifier.</summary>
    private const string ValueColumn = "value";

    /// <summary>Second committed generation.</summary>
    private const long SecondVersion = 2;

    /// <summary>Third committed generation.</summary>
    private const long ThirdVersion = 3;

    /// <summary>A lost confirmation requires reopening before another write can reuse staged pages.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LostConfirmationRequiresReopen()
    {
        using var file = new TemporaryFile();
        await using (var stream = File.Open(file.Path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            var initial = await PageManifest.OpenAsync(stream, Columns, CancellationToken.None);
            await using var database = new PagedDatabase(stream, initial, CacheBytes, static (manifest, target) =>
            {
                manifest.Publish(target);
                throw new IOException("Lost publication confirmation.");
            });
            await Assert.ThrowsAsync<IOException>(async () => await database.AppendAsync(Rows(0, 1), CancellationToken.None));
            await Assert.That(database.Current.Count).IsEqualTo(0L);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await database.AppendAsync(Rows(1, 1), CancellationToken.None));
        }

        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(reopened.Current.Count).IsEqualTo(1L);
        await Assert.That(await reopened.AppendAsync(Rows(1, 1), CancellationToken.None)).IsEqualTo(SecondVersion);
    }

    /// <summary>An empty append preserves the initial version.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EmptyAppendPreservesVersion()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(database.Current.Version).IsEqualTo(0L);
        await Assert.That(database.Current.Count).IsEqualTo(0L);
        await Assert.That(database.Current.Columns).IsEqualTo(Columns);
        await Assert.That(await database.AppendAsync(Rows(0, 0), CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await database.Current.FindAsync(0, CancellationToken.None)).IsNull();
        await Assert.That(await database.Current.CountAtLeastAsync(1, long.MinValue, CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Generation exhaustion preserves empty append semantics and rejects publication.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExhaustedGenerationRejectsOnlyNonemptyAppend()
    {
        using var file = new TemporaryFile();
        await using (var stream = File.Open(file.Path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            stream.SetLength(FirstPageOffset);
            new PageManifest(long.MaxValue, Columns, 0, PageManifest.First, 0).Publish(stream);
        }

        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            await Assert.That(await database.AppendAsync(Rows(0, 0), CancellationToken.None)).IsEqualTo(long.MaxValue);
            await Assert.ThrowsAsync<OverflowException>(async () => await database.AppendAsync(Rows(0, 1), CancellationToken.None));
            await Assert.That(database.Current.Count).IsEqualTo(0L);
        }

        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(reopened.Current.Version).IsEqualTo(long.MaxValue);
        await Assert.That(reopened.Current.Count).IsEqualTo(0L);
    }

    /// <summary>Large scans and seeks remain correct with a small resident cache.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LargeScanAndSeeksRespectCacheBudget()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(await database.AppendAsync(Rows(0, LargeRowCount), CancellationToken.None)).IsEqualTo(1L);
        var snapshot = database.Current;
        long seen = 0;
        await foreach (var row in snapshot.ScanAsync(CancellationToken.None))
        {
            await Assert.That(row[0]).IsEqualTo(seen);
            await Assert.That(row[1]).IsEqualTo(-seen);
            await Assert.That(database.ResidentBytes).IsLessThanOrEqualTo(CacheBytes);
            seen++;
        }

        await Assert.That(seen).IsEqualTo((long)LargeRowCount);
        await Assert.That(snapshot.Count).IsEqualTo((long)LargeRowCount);
        const int middle = LargeRowCount / 2;
        foreach (var key in new long[] { 0, middle, LargeRowCount - 1 })
        {
            var row = await snapshot.FindAsync(key, CancellationToken.None);
            await Assert.That(row).IsNotNull();
            await Assert.That(row![0]).IsEqualTo(key);
            await Assert.That(row[1]).IsEqualTo(-key);
        }

        await Assert.That(await snapshot.FindAsync(-1, CancellationToken.None)).IsNull();
        await Assert.That(await snapshot.FindAsync(LargeRowCount, CancellationToken.None)).IsNull();
        await Assert.That(await snapshot.CountAtLeastAsync(1, -middle, CancellationToken.None)).IsEqualTo((long)middle + 1);
        await Assert.That(await snapshot.CountAtLeastAsync(1, long.MaxValue, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(database.Misses).IsGreaterThan(0L);
        await Assert.That(database.ResidentBytes).IsLessThanOrEqualTo(CacheBytes);
    }

    /// <summary>Committed versions survive reopen and additional appends.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReopenPreservesCommittedRows()
    {
        using var file = new TemporaryFile();
        const int firstCount = 100;
        const int secondCount = 20;
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, firstCount), CancellationToken.None);
            await Assert.That(await database.AppendAsync(Rows(firstCount, secondCount), CancellationToken.None)).IsEqualTo(SecondVersion);
        }

        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(reopened.Current.Version).IsEqualTo(SecondVersion);
        await Assert.That(reopened.Current.Count).IsEqualTo((long)(firstCount + secondCount));
        await Assert.That(await reopened.Current.FindAsync(firstCount, CancellationToken.None)).IsNotNull();
        await Assert.That(await reopened.AppendAsync(Rows(firstCount + secondCount, 1), CancellationToken.None)).IsEqualTo(ThirdVersion);
    }

    /// <summary>A watcher sees initial state and commits while old snapshots remain unchanged.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WatchPublishesIsolatedSnapshots()
    {
        using var file = new TemporaryFile();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, deadline.Token);
        await using var watch = database.WatchAsync(deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var initial = watch.Current;
        _ = await database.AppendAsync(Rows(0, 1), deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var first = watch.Current;
        _ = await database.AppendAsync(Rows(1, 1), deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Version).IsEqualTo(SecondVersion);
        await Assert.That(watch.Current.Count).IsEqualTo(SecondVersion);
        await Assert.That(initial.Count).IsEqualTo(0L);
        await Assert.That(first.Version).IsEqualTo(1L);
        await Assert.That(first.Count).IsEqualTo(1L);
        await Assert.That(await first.FindAsync(1, deadline.Token)).IsNull();
        await Assert.That(await first.CountAtLeastAsync(0, long.MinValue, deadline.Token)).IsEqualTo(1L);
    }

    /// <summary>Duplicate keys and incorrect widths cannot partially commit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidRowsRollbackAppend()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(async () => await database.AppendAsync(ProvidedRows([1, 1], [1, Columns]), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(async () => await database.AppendAsync(ProvidedRows([1, 1], [Columns]), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(async () => await database.AppendAsync(Rows(0, 1), CancellationToken.None));
        await Assert.That(database.Current.Version).IsEqualTo(1L);
        await Assert.That(database.Current.Count).IsEqualTo(1L);
        await Assert.That(await database.Current.FindAsync(1, CancellationToken.None)).IsNull();
        await Assert.That(await database.AppendAsync(Rows(1, 1), CancellationToken.None)).IsEqualTo(SecondVersion);
    }

    /// <summary>A producer failure after many pages preserves the previous durable commit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProducerFailureRollsBackWrittenPages()
    {
        using var file = new TemporaryFile();
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await database.AppendAsync(FailingRows(), CancellationToken.None));
            await Assert.That(database.Current.Count).IsEqualTo(1L);
            await Assert.That(database.Current.Version).IsEqualTo(1L);
        }

        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(reopened.Current.Count).IsEqualTo(1L);
        await Assert.That(await reopened.Current.FindAsync(1, CancellationToken.None)).IsNull();
        await Assert.That(await reopened.AppendAsync(Rows(1, 1), CancellationToken.None)).IsEqualTo(SecondVersion);
    }

    /// <summary>Cancellation during ingestion rolls back staged rows and permits retry.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationRollsBackAppend()
    {
        using var file = new TemporaryFile();
        using var cancellation = new CancellationTokenSource();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await database.AppendAsync(CancelingRows(cancellation), cancellation.Token));
        await Assert.That(database.Current.Count).IsEqualTo(0L);
        await Assert.That(database.Current.Version).IsEqualTo(0L);
        await Assert.That(await database.AppendAsync(Rows(0, 1), CancellationToken.None)).IsEqualTo(1L);
    }

    /// <summary>A mismatching persisted schema is rejected.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReopenRejectsMismatchedSchema()
    {
        using var file = new TemporaryFile();
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
        }

        const int differentColumns = Columns + 1;
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await using var rejected = await PagedDatabase.OpenAsync(file.Path, differentColumns, CacheBytes, CancellationToken.None);
        });
    }

    /// <summary>Corrupted committed pages cannot produce silently incorrect rows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CorruptDataPageIsRejected()
    {
        using var file = new TemporaryFile();
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, LargeRowCount), CancellationToken.None);
        }

        await using (var stream = new FileStream(file.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            stream.Position = FirstPageOffset;
            var original = stream.ReadByte();
            stream.Position = FirstPageOffset;
            stream.WriteByte((byte)(original ^ byte.MaxValue));
        }

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
            await foreach (var row in reopened.Current.ScanAsync(CancellationToken.None))
            {
                _ = row;
            }
        });
    }

    /// <summary>Signed keys include both extremes without unsigned ordering assumptions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SignedExtremeKeysRoundTrip()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(ProvidedRows([long.MinValue, long.MaxValue], [-1, 0], [long.MaxValue, long.MinValue]), CancellationToken.None);
        foreach (var key in new long[] { long.MinValue, -1, long.MaxValue })
        {
            var row = await database.Current.FindAsync(key, CancellationToken.None);
            await Assert.That(row).IsNotNull();
            await Assert.That(row![0]).IsEqualTo(key);
        }

        await Assert.That(await database.Current.CountAtLeastAsync(1, 0, CancellationToken.None)).IsEqualTo(SecondVersion);
    }

    /// <summary>SQL registration reads the pinned snapshot in complete and partial batches.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ApplicationTableReadsPinnedSnapshot()
    {
        using var file = new TemporaryFile();
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        const int rowCount = 257;
        _ = await paged.AppendAsync(Rows(0, rowCount), CancellationToken.None);
        var function = paged.Current.AsTable(FunctionName, "id", ValueColumn);
        var database = new Database([], [new ApplicationTableExtension(nameof(paged), "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD paged", CancellationToken.None);
        _ = await paged.AppendAsync(Rows(rowCount, 1), CancellationToken.None);
        long count = 0;
        await foreach (var row in database.Current.QuerySql("SELECT id, value FROM app_paged() ORDER BY id", CancellationToken.None))
        {
            await Assert.That(row["id"]).IsEqualTo(count);
            await Assert.That(row[ValueColumn]).IsEqualTo(-count);
            count++;
        }

        await Assert.That(count).IsEqualTo((long)rowCount);
        await foreach (var row in database.Current.QuerySql("SELECT id FROM app_paged() LIMIT 1", CancellationToken.None))
        {
            await Assert.That(row["id"]).IsEqualTo(0L);
        }

        await Assert.That(() => paged.Current.AsTable(FunctionName, "id")).Throws<ArgumentException>();
        await Assert.That(() => paged.Current.AsTable(FunctionName, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>An empty SQL table produces no batches.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EmptyApplicationTableProducesNoRows()
    {
        using var file = new TemporaryFile();
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        var database = new Database([], [new ApplicationTableExtension(nameof(paged), "1.0.0", [paged.Current.AsTable(FunctionName, "id", ValueColumn)])]);
        _ = await database.ExecuteSqlAsync("LOAD paged", CancellationToken.None);
        long count = 0;
        await foreach (var row in database.Current.QuerySql("SELECT id FROM app_paged()", CancellationToken.None))
        {
            _ = row;
            count++;
        }

        await Assert.That(count).IsEqualTo(0L);
    }

    /// <summary>Read cancellation applies to each public asynchronous entry point.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CanceledReadsAndOpenAreRejected()
    {
        using var file = new TemporaryFile();
        using var cancellation = new CancellationTokenSource();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await database.Current.FindAsync(0, cancellation.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await database.Current.CountAtLeastAsync(0, 0, cancellation.Token));
        await using var scan = database.Current.ScanAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await scan.MoveNextAsync());
        await using var watch = database.WatchAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await watch.MoveNextAsync());
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await using var rejected = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, cancellation.Token);
        });
    }

    /// <summary>Invalid ordinals and sparse keys do not return misleading results.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SparseKeysAndReturnedRowsAreIndependent()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(ProvidedRows([0, 0], [Columns, 1]), CancellationToken.None);
        await Assert.That(await database.Current.FindAsync(1, CancellationToken.None)).IsNull();
        var row = await database.Current.FindAsync(0, CancellationToken.None);
        row![1] = long.MaxValue;
        var reread = await database.Current.FindAsync(0, CancellationToken.None);
        await Assert.That(reread![1]).IsEqualTo(0L);
        await Assert.That(database.Hits).IsGreaterThan(0L);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await database.Current.CountAtLeastAsync(-1, 0, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await database.Current.CountAtLeastAsync(Columns, 0, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await database.AppendAsync(null!, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(async () => await database.AppendAsync(ProvidedRows((long[])null!), CancellationToken.None));
    }

    /// <summary>Disposal is idempotent and completes active watchers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RepeatedDisposeCompletesWatchers()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await using var watch = database.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await database.DisposeAsync();
        await database.DisposeAsync();
        await Assert.That(await watch.MoveNextAsync()).IsFalse();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await database.AppendAsync(Rows(0, 1), CancellationToken.None));
        await using var rejected = database.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await rejected.MoveNextAsync());
    }

    /// <summary>Invalid schema widths and undersized cache budgets fail before opening storage.</summary>
    /// <param name="columns">Requested width.</param>
    /// <param name="cacheBytes">Requested cache budget.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, CacheBytes)]
    [Arguments(65, CacheBytes)]
    [Arguments(Columns, 0L)]
    public async Task InvalidOpenOptionsAreRejected(int columns, long cacheBytes)
    {
        using var file = new TemporaryFile();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await using var rejected = await PagedDatabase.OpenAsync(file.Path, columns, cacheBytes, CancellationToken.None);
        });
        await Assert.That(File.Exists(file.Path)).IsFalse();
    }

    /// <summary>Missing manifests and truncated committed data fail safely.</summary>
    /// <param name="length">Truncated file length.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(FirstPageOffset)]
    public async Task InvalidFileIsRejected(long length)
    {
        using var file = new TemporaryFile();
        await File.WriteAllBytesAsync(file.Path, new byte[length], CancellationToken.None);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await using var rejected = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        });
    }

    /// <summary>A damaged newest commit falls back to the intact previous root.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DamagedLatestManifestFallsBackToPreviousCommit()
    {
        using var file = new TemporaryFile();
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
            _ = await database.AppendAsync(Rows(1, 1), CancellationToken.None);
        }

        var bytes = await File.ReadAllBytesAsync(file.Path, CancellationToken.None);
        bytes[0] ^= byte.MaxValue;
        await File.WriteAllBytesAsync(file.Path, bytes, CancellationToken.None);
        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(reopened.Current.Version).IsEqualTo(1L);
        await Assert.That(reopened.Current.Count).IsEqualTo(1L);
        await Assert.That(await reopened.Current.FindAsync(1, CancellationToken.None)).IsNull();
        await Assert.That(await reopened.AppendAsync(Rows(1, 1), CancellationToken.None)).IsEqualTo(SecondVersion);
    }

    /// <summary>A committed file truncated inside its data cannot be opened.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TruncatedCommittedDataIsRejected()
    {
        using var file = new TemporaryFile();
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
        }

        await using (var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            stream.SetLength(FirstPageOffset);
        }

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await using var rejected = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        });
    }

    /// <summary>Structurally invalid commit records remain invalid with an intact checksum.</summary>
    /// <param name="offset">Metadata field byte offset.</param>
    /// <param name="value">Invalid field value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(GenerationOffset, -1L)]
    [Arguments(GenerationOffset, 1L)]
    [Arguments(EndOffset, 1L)]
    [Arguments(CountOffset, -1L)]
    [Arguments(CountOffset, 1L)]
    [Arguments(CountOffset, long.MaxValue)]
    [Arguments(EndOffset, long.MaxValue)]
    [Arguments(WidthOffset, 0L)]
    [Arguments(WidthOffset, (long)InvalidColumns)]
    public async Task InvalidManifestFieldsAreRejected(int offset, long value)
    {
        using var file = new TemporaryFile();
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            await Assert.That(database.Current.Count).IsEqualTo(0L);
        }

        var bytes = await File.ReadAllBytesAsync(file.Path, CancellationToken.None);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(offset), value);
        const int digestOffset = ManifestSize - SHA256.HashSizeInBytes;
        _ = SHA256.HashData(bytes.AsSpan(0, digestOffset), bytes.AsSpan(digestOffset, SHA256.HashSizeInBytes));
        await File.WriteAllBytesAsync(file.Path, bytes, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await using var rejected = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        });
    }

    /// <summary>A checksummed row count cannot exceed its data-page capacity.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ManifestCountCannotExceedPageCapacity()
    {
        using var file = new TemporaryFile();
        await using (var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
            _ = await database.AppendAsync(Rows(1, 1), CancellationToken.None);
        }

        var bytes = await File.ReadAllBytesAsync(file.Path, CancellationToken.None);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(CountOffset), long.MaxValue);
        const int digestOffset = ManifestSize - SHA256.HashSizeInBytes;
        _ = SHA256.HashData(bytes.AsSpan(0, digestOffset), bytes.AsSpan(digestOffset, SHA256.HashSizeInBytes));
        await File.WriteAllBytesAsync(file.Path, bytes, CancellationToken.None);
        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(reopened.Current.Version).IsEqualTo(1L);
        await Assert.That(reopened.Current.Count).IsEqualTo(1L);
    }

    /// <summary>Extensionless paths use the normal database extension and readers can stop early.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExtensionlessOpenAndEarlyScanDisposal()
    {
        using var file = new TemporaryFile();
        var extensionless = System.IO.Path.ChangeExtension(file.Path, null);
        await using (var database = await PagedDatabase.OpenAsync(extensionless, Columns, CacheBytes, CancellationToken.None))
        {
            _ = await database.AppendAsync(Rows(0, Columns), CancellationToken.None);
            await using var scan = database.Current.ScanAsync(CancellationToken.None).GetAsyncEnumerator();
            await Assert.That(await scan.MoveNextAsync()).IsTrue();
            await Assert.That(scan.Current[0]).IsEqualTo(0L);
        }

        await Assert.That(File.Exists(file.Path)).IsTrue();
        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(await reopened.AppendAsync(Rows(0, 0), CancellationToken.None)).IsEqualTo(1L);
    }

    /// <summary>A pending watch resumes on publication and completes when its owner closes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PendingWatchResumesOnCommitAndShutdown()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await using var watch = database.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var commit = watch.MoveNextAsync();
        await Assert.That(commit.IsCompleted).IsFalse();
        _ = await database.AppendAsync(Rows(0, 1), CancellationToken.None);
        await Assert.That(await commit).IsTrue();
        await Assert.That(watch.Current.Count).IsEqualTo(1L);
        var shutdown = watch.MoveNextAsync();
        await Assert.That(shutdown.IsCompleted).IsFalse();
        await database.DisposeAsync();
        await Assert.That(await shutdown).IsFalse();
    }

    /// <summary>Iterator cancellation honors a separately supplied enumeration token.</summary>
    /// <param name="separateToken">Whether enumeration supplies a distinct cancellation source.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EnumerationCancellationStopsWatchAndScan(bool separateToken)
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(Rows(0, Columns), CancellationToken.None);
        using var methodCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        var enumerationToken = separateToken ? enumerationCancellation.Token : CancellationToken.None;
        await using var scan = database.Current.ScanAsync(methodCancellation.Token).GetAsyncEnumerator(enumerationToken);
        await using var watch = database.WatchAsync(methodCancellation.Token).GetAsyncEnumerator(enumerationToken);
        await Assert.That(await scan.MoveNextAsync()).IsTrue();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var pending = watch.MoveNextAsync().AsTask();
        await (separateToken ? enumerationCancellation : methodCancellation).CancelAsync();
        await Assert.That(async () => await pending).Throws<OperationCanceledException>();
        await Assert.That(async () => await scan.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(database.Current.Count).IsEqualTo((long)Columns);
    }

    /// <summary>Linked iterator tokens release their registration after normal scan and watch completion.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinkedIteratorTokensAllowNormalCompletion()
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(Rows(0, Columns), CancellationToken.None);
        using var methodCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        var count = 0;
        await foreach (var row in database.Current.ScanAsync(methodCancellation.Token).WithCancellation(enumerationCancellation.Token))
        {
            await Assert.That(row[0]).IsEqualTo((long)count);
            count++;
        }

        await Assert.That(count).IsEqualTo(Columns);
        await using var watch = database.WatchAsync(methodCancellation.Token).GetAsyncEnumerator(enumerationCancellation.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await database.DisposeAsync();
        await Assert.That(await watch.MoveNextAsync()).IsFalse();
    }

    /// <summary>Publication waits for asynchronous producer cleanup, including a failed cleanup.</summary>
    /// <param name="failDisposal">Whether producer cleanup fails.</param>
    /// <param name="failProducer">Whether asynchronous row production fails.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task AppendWaitsForProducerDisposal(bool failDisposal, bool failProducer)
    {
        using var file = new TemporaryFile();
        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        var producer = new SuspendedRows();
        var append = database.AppendAsync(producer, CancellationToken.None).AsTask();
        await producer.Started.Task;
        await Assert.That(append.IsCompleted).IsFalse();
        if (failProducer)
        {
            producer.RowReady.SetException(new IOException("Injected asynchronous producer failure."));
        }
        else
        {
            producer.RowReady.SetResult(true);
        }

        await producer.Disposing.Task;
        await Assert.That(database.Current.Count).IsEqualTo(0L);
        await Assert.That(append.IsCompleted).IsFalse();
        if (failDisposal)
        {
            producer.DisposeReady.SetException(new IOException("Injected producer cleanup failure."));
        }
        else
        {
            producer.DisposeReady.SetResult();
        }

        if (failDisposal || failProducer)
        {
            await Assert.That(async () => await append).Throws<IOException>();
            await Assert.That(database.Current.Count).IsEqualTo(0L);
            await Assert.That(await database.AppendAsync(Rows(0, 1), CancellationToken.None)).IsEqualTo(1L);
        }
        else
        {
            await Assert.That(await append).IsEqualTo(1L);
        }

        await database.DisposeAsync();
        await using var reopened = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        await Assert.That(reopened.Current.Count).IsEqualTo(1L);
        await Assert.That((await reopened.Current.FindAsync(0, CancellationToken.None))![0]).IsEqualTo(0L);
    }

    /// <summary>A failed open awaits stream cleanup before returning the recovery error.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FailedOpenWaitsForStreamCleanup()
    {
        var file = new TemporaryFile();
        try
        {
            await File.WriteAllBytesAsync(file.Path, new byte[1], CancellationToken.None);
            var stream = new SuspendedDisposeStream(file.Path);
            var opening = PagedDatabase.OpenAsync(stream, Columns, CacheBytes, CancellationToken.None);
            await stream.Disposing.Task;
            var completedBeforeCleanup = opening.IsCompleted;
            stream.DisposeReady.SetResult();
            var rejected = false;
            try
            {
                _ = await opening;
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }

            await Assert.That(completedBeforeCleanup).IsFalse();
            await Assert.That(rejected).IsTrue();
            await using var reopened = File.Open(file.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await Assert.That(reopened.Length).IsEqualTo(1L);
        }
        finally
        {
            file.Dispose();
        }
    }

    /// <summary>Streams generated ordered rows.</summary>
    /// <param name="start">First key.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Independent rows.</returns>
    private static async IAsyncEnumerable<long[]> Rows(int start, int count, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long key = start + index;
            yield return [key, -key];
        }
    }

    /// <summary>Streams explicit test rows.</summary>
    /// <param name="rows">Input rows.</param>
    /// <returns>Provided rows.</returns>
    private static async IAsyncEnumerable<long[]> ProvidedRows(params long[][] rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }

    /// <summary>Fails after staging a large stream.</summary>
    /// <returns>Rows before the injected failure.</returns>
    /// <exception cref="InvalidOperationException">The producer deliberately fails.</exception>
    private static async IAsyncEnumerable<long[]> FailingRows()
    {
        await foreach (var row in Rows(1, LargeRowCount))
        {
            yield return row;
        }

        throw new InvalidOperationException("Injected producer failure.");
    }

    /// <summary>Cancels after staging a large stream.</summary>
    /// <param name="cancellation">Append cancellation source.</param>
    /// <returns>Rows before cancellation.</returns>
    private static async IAsyncEnumerable<long[]> CancelingRows(CancellationTokenSource cancellation)
    {
        await foreach (var row in Rows(0, LargeRowCount))
        {
            yield return row;
        }

        await cancellation.CancelAsync();
        cancellation.Token.ThrowIfCancellationRequested();
    }

    /// <summary>Suspends stream cleanup until the test releases the durability boundary.</summary>
    /// <param name="path">Owned test file.</param>
    private sealed class SuspendedDisposeStream(string path) : FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
    {
        /// <summary>Gets the cleanup request signal.</summary>
        internal TaskCompletionSource Disposing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the cleanup completion barrier.</summary>
        internal TaskCompletionSource DisposeReady { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public override async ValueTask DisposeAsync()
        {
            Disposing.SetResult();
            await DisposeReady.Task;
            await base.DisposeAsync();
        }
    }

    /// <summary>Suspends row delivery and cleanup independently so publication ordering can be checked.</summary>
    private sealed class SuspendedRows : IAsyncEnumerable<long[]>, IAsyncEnumerator<long[]>
    {
        /// <summary>Whether the single row has been requested.</summary>
        private int _moved;

        /// <inheritdoc/>
        public long[] Current => [0, 0];

        /// <summary>Gets the row request signal.</summary>
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the row delivery barrier.</summary>
        internal TaskCompletionSource<bool> RowReady { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the cleanup request signal.</summary>
        internal TaskCompletionSource Disposing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the cleanup completion barrier.</summary>
        internal TaskCompletionSource DisposeReady { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public IAsyncEnumerator<long[]> GetAsyncEnumerator(CancellationToken cancellationToken = default) => this;

        /// <inheritdoc/>
        public ValueTask<bool> MoveNextAsync()
        {
            if (Interlocked.Exchange(ref _moved, 1) != 0)
            {
                return ValueTask.FromResult(false);
            }

            Started.SetResult();
            return new(RowReady.Task);
        }

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Disposing.SetResult();
            return new(DisposeReady.Task);
        }
    }

    /// <summary>Owns a unique test file.</summary>
    private sealed class TemporaryFile : IDisposable
    {
        /// <summary>Gets the unique database path.</summary>
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"reactivedb-paged-{Guid.NewGuid():N}.dbrx");

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => File.Delete(Path);
    }
}
