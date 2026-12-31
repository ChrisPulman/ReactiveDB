// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Paged;

namespace ReactiveDB.Paged.Tests;

/// <summary>Checks that stores are published complete and that staged stores are cleaned.</summary>
public sealed class PagedFileTests
{
    /// <summary>Generated identifier.</summary>
    private const string Id = "0123456789abcdef0123456789abcdef";

    /// <summary>Test schema width.</summary>
    private const int Columns = 2;

    /// <summary>An open removes only free files with an exact generated name of this store.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OpenRemovesOnlyItsStagedStores()
    {
        using var file = new StoreFile();
        await file.CommitAsync(1);
        var removed = $"{file.Path}.{Id}.tmp";
        var used = $"{file.Path}.{Id[1..]}0.tmp";
        var locked = $"{file.Path}.{Id[1..]}1.tmp";
        string[] kept = [$"{file.Path}.tmp", $"{file.Path}.{Id[1..].ToUpperInvariant()}F.tmp", $"{file.Path[..^1]}y.{Id}.tmp"];
        foreach (var path in (string[])[.. kept, removed, locked])
        {
            await File.WriteAllTextAsync(path, "staged");
        }

        File.SetAttributes(locked, FileAttributes.ReadOnly);

        await using (new FileStream(used, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await Assert.That(await file.VersionAsync()).IsEqualTo(1);
        }

        await Assert.That(File.Exists(removed)).IsFalse();
        await Assert.That(File.Exists(used)).IsTrue();
        await Assert.That(File.Exists(locked)).IsTrue();
        File.SetAttributes(locked, FileAttributes.Normal);
        await Assert.That(Array.TrueForAll(kept, File.Exists)).IsTrue();
    }

    /// <summary>A store that another process published first is kept.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PublishedStoreWins()
    {
        using var file = new StoreFile();
        await file.CommitAsync(1);
        var staged = $"{file.Path}.{Id}.tmp";
        PagedFile.Create(file.Path, staged, Columns, StorageBarrier.Platform);
        await Assert.That(File.Exists(staged)).IsFalse();
        await Assert.That(await file.VersionAsync()).IsEqualTo(1);
    }

    /// <summary>A failed creation leaves no file with the store name.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FailedCreationPublishesNothing()
    {
        using var file = new StoreFile();
        var missing = Path.Combine(file.Path, "missing", "store.dbrx");
        await Assert.That(() => PagedFile.Create(missing, $"{missing}.{Id}.tmp", Columns, StorageBarrier.Platform)).Throws<IOException>();
        await Assert.That(File.Exists(missing)).IsFalse();
    }

    /// <summary>A new store is durable: its file is flushed before the rename, and its directory after it.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CreationFlushesFileAndDirectory()
    {
        using var file = new StoreFile();
        var staged = $"{file.Path}.{Id}.tmp";
        var calls = new BarrierCalls(file.Path, null);
        PagedFile.Create(file.Path, staged, Columns, new(calls));
        await Assert.That(calls.Flushed).IsEquivalentTo((string[])[$"{staged} False", $"{Path.GetDirectoryName(file.Path)} True"]);
        await Assert.That(await file.VersionAsync()).IsEqualTo(0);
    }

    /// <summary>A failed directory flush is reported and not mistaken for a store of another process.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FailedDirectoryFlushIsReported()
    {
        using var file = new StoreFile();
        var staged = $"{file.Path}.{Id}.tmp";
        var calls = new BarrierCalls(file.Path, Path.GetDirectoryName(file.Path));
        await Assert.That(() => PagedFile.Create(file.Path, staged, Columns, new(calls))).Throws<IOException>();
        await Assert.That(File.Exists(staged)).IsFalse();
    }

    /// <summary>An empty store is not opened before its directory entry is durable, also when its creation failed at that point.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReopenConfirmsDirectoryOfEmptyStore()
    {
        using var file = new StoreFile();
        var directory = Path.GetDirectoryName(file.Path);
        await Assert.That(() => PagedFile.Open(file.Path, Columns, new(new BarrierCalls(file.Path, directory)))).Throws<IOException>();
        await Assert.That(() => PagedFile.Open(file.Path, Columns, new(new BarrierCalls(file.Path, directory)))).Throws<IOException>();

        var calls = new BarrierCalls(file.Path, null);
        await PagedFile.Open(file.Path, Columns, new(calls)).DisposeAsync();
        await Assert.That(calls.Flushed).IsEquivalentTo((string[])[$"{directory} True"]);

        await file.CommitAsync(1);
        calls.Flushed.Clear();
        await PagedFile.Open(file.Path, Columns, new(calls)).DisposeAsync();
        await Assert.That(calls.Flushed).IsEmpty();
    }

    /// <summary>Records flushes instead of executing them.</summary>
    /// <param name="published">Final store name.</param>
    /// <param name="failing">Path whose flush fails, or null.</param>
    private sealed class BarrierCalls(string published, string? failing) : IStorageBarrierCalls
    {
        /// <summary>Handle of every opened path.</summary>
        private const nint Handle = 1;

        /// <summary>Path of the open handle.</summary>
        private string _open = string.Empty;

        /// <summary>Gets each flushed path and whether the store had its final name at that time.</summary>
        internal List<string> Flushed { get; } = [];

        /// <inheritdoc/>
        public (nint Handle, int Error) Open(string path)
        {
            _open = path;
            return (Handle, 0);
        }

        /// <inheritdoc/>
        public (bool Succeeded, int Error) Flush(nint handle)
        {
            Flushed.Add($"{_open} {File.Exists(published)}");
            return (_open != failing, 0);
        }

        /// <inheritdoc/>
        public (bool Succeeded, int Error) Close(nint handle) => (true, 0);
    }
}
