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
        PagedFile.Create(file.Path, staged, Columns);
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
        await Assert.That(() => PagedFile.Create(missing, $"{missing}.{Id}.tmp", Columns)).Throws<IOException>();
        await Assert.That(File.Exists(missing)).IsFalse();
    }
}
