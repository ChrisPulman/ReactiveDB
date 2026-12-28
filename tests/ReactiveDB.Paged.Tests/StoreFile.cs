// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using ReactiveDB.Paged;

namespace ReactiveDB.Paged.Tests;

/// <summary>Owns a paged store whose bytes a test can change.</summary>
internal sealed class StoreFile : IDisposable
{
    /// <summary>Two-column test schema.</summary>
    private const int Columns = 2;

    /// <summary>Bounded resident page budget.</summary>
    private const long CacheBytes = 65_536;

    /// <summary>One page or commit slot.</summary>
    private const int Page = 16_384;

    /// <summary>First byte that earlier versions do not write in a slot.</summary>
    private const int Marker = 48;

    /// <summary>Bytes of a page that earlier versions do not write.</summary>
    private const int Tag = 24;

    /// <summary>Private folder.</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    /// <summary>Gets the store path.</summary>
    internal string Path => System.IO.Path.Combine(_directory.FullName, "store.dbrx");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _directory.Delete(true);

    /// <summary>Copies a file that the library of commit b298ca09 wrote, before slots had a confirmation.</summary>
    /// <param name="name">Fixture name.</param>
    /// <returns>Private copy.</returns>
    /// <exception cref="DirectoryNotFoundException">The repository folder cannot be found.</exception>
    internal static StoreFile Earlier(string name)
    {
        var folder = System.IO.Path.Combine("tests", "ReactiveDB.Paged.Tests", "Fixtures");
        var directory = AppContext.BaseDirectory;
        while (!Directory.Exists(System.IO.Path.Combine(directory, folder)))
        {
            directory = System.IO.Path.GetDirectoryName(directory) ?? throw new DirectoryNotFoundException(folder);
        }

        var result = new StoreFile();
        File.Copy(System.IO.Path.Combine(directory, folder, $"earlier-{name}.dbrx"), result.Path);
        return result;
    }

    /// <summary>Recomputes the checksum of a page or slot.</summary>
    /// <param name="page">Changed bytes.</param>
    internal static void Seal(Span<byte> page) => _ = SHA256.HashData(page[..^SHA256.HashSizeInBytes], page[^SHA256.HashSizeInBytes..]);

    /// <summary>Opens the store.</summary>
    /// <returns>Open store.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<PagedDatabase> OpenAsync() => PagedDatabase.OpenAsync(Path, Columns, CacheBytes, CancellationToken.None);

    /// <summary>Adds commits of one row each.</summary>
    /// <param name="count">Number of commits.</param>
    /// <returns>Completion of the acknowledged commits.</returns>
    internal async Task CommitAsync(int count)
    {
        await using var database = await OpenAsync();
        for (var index = 0; index < count; index++)
        {
            _ = await database.AppendAsync(Row(database.Current.Count), CancellationToken.None);
        }
    }

    /// <summary>Runs one commit and records its page and slot writes in order.</summary>
    /// <param name="commits">Commits already in the file.</param>
    /// <returns>Offsets and bytes.</returns>
    internal async Task<List<(long Offset, byte[] Data)>> RecordCommitAsync(int commits)
    {
        var writes = new List<(long Offset, byte[] Data)>();
        var stream = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, 1, FileOptions.Asynchronous);
        var manifest = await ManifestRecovery.OpenAsync(stream, Columns, CancellationToken.None);
        await using var database = new PagedDatabase(stream, manifest, CacheBytes, (slot, target) =>
        {
            if (writes.Count == 0)
            {
                writes.Add(Read(target, manifest.End));
            }

            slot.Publish(target);
            writes.Add(Read(target, slot.Version % PageManifest.First));
        });
        _ = await database.AppendAsync(Row(commits), CancellationToken.None);
        return writes;
    }

    /// <summary>Reads the whole file.</summary>
    /// <returns>File bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<byte[]> ReadAsync() => File.ReadAllBytesAsync(Path);

    /// <summary>Replaces the whole file.</summary>
    /// <param name="bytes">File bytes.</param>
    /// <returns>Write completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task WriteAsync(byte[] bytes) => File.WriteAllBytesAsync(Path, bytes);

    /// <summary>Changes one bit.</summary>
    /// <param name="offset">File offset.</param>
    /// <returns>Write completion.</returns>
    internal async Task FlipAsync(int offset)
    {
        var bytes = await ReadAsync();
        bytes[offset] ^= 1;
        await WriteAsync(bytes);
    }

    /// <summary>Gives the file the bytes that an earlier version writes.</summary>
    /// <returns>Write completion.</returns>
    internal async Task RemoveRecordsAsync()
    {
        var bytes = await ReadAsync();
        for (var offset = 0; offset < bytes.Length; offset += Page)
        {
            var page = bytes.AsSpan(offset, Page);
            if (!page.ContainsAnyExcept((byte)0))
            {
                continue;
            }

            if (offset < PageManifest.First * Page)
            {
                page[Marker..^SHA256.HashSizeInBytes].Clear();
            }
            else
            {
                page[^(SHA256.HashSizeInBytes + Tag)..^SHA256.HashSizeInBytes].Clear();
            }

            Seal(page);
        }

        await WriteAsync(bytes);
    }

    /// <summary>Opens the store and reads its version.</summary>
    /// <returns>Recovered version.</returns>
    internal async Task<long> VersionAsync()
    {
        await using var database = await OpenAsync();
        return database.Current.Version;
    }

    /// <summary>Reads every row of the recovered version.</summary>
    /// <param name="count">Expected rows, one for each commit.</param>
    /// <returns>Assertion completion.</returns>
    internal async Task AssertRowsAsync(long count)
    {
        await using var database = await OpenAsync();
        var key = 0L;
        await foreach (var row in database.Current.ScanAsync(CancellationToken.None))
        {
            await Assert.That(row[0]).IsEqualTo(key);
            key++;
        }

        await Assert.That(key).IsEqualTo(count);
    }

    /// <summary>Requires the documented failure.</summary>
    /// <returns>Assertion completion.</returns>
    internal async Task AssertInvalidAsync() => await Assert.ThrowsAsync<InvalidDataException>(async () => await VersionAsync());

    /// <summary>Provides the single row of a commit.</summary>
    /// <param name="key">Row key.</param>
    /// <returns>One row.</returns>
    private static async IAsyncEnumerable<long[]> Row(long key)
    {
        await Task.CompletedTask;
        yield return [key, -key];
    }

    /// <summary>Reads one page from an open file.</summary>
    /// <param name="file">Open store.</param>
    /// <param name="number">Page number.</param>
    /// <returns>Offset and bytes.</returns>
    private static (long Offset, byte[] Data) Read(FileStream file, long number)
    {
        var data = new byte[Page];
        _ = RandomAccess.Read(file.SafeFileHandle, data, number * Page);
        return (number * Page, data);
    }
}
