// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Paged;

/// <summary>Creates complete store files, so that an empty or shortened file always means damage.</summary>
internal static class PagedFile
{
    /// <summary>Suffix of a store that is not yet published.</summary>
    private const string Staged = ".tmp";

    /// <summary>Characters of a generated identifier, which is always lowercase.</summary>
    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789abcdef");

    /// <summary>Opens an existing store, or publishes a new one under its name first.</summary>
    /// <param name="path">Absolute store path.</param>
    /// <param name="columns">Validated schema width.</param>
    /// <param name="barrier">Forces the file and its directory entry to stable storage.</param>
    /// <returns>Exclusive file.</returns>
    /// <exception cref="IOException">The store could not be opened, published or made durable.</exception>
    internal static FileStream Open(string path, int columns, StorageBarrier barrier)
    {
        if (!File.Exists(path))
        {
            Create(path, $"{path}.{Guid.NewGuid():N}{Staged}", columns, barrier);
        }
        else if (new FileInfo(path).Length <= PageManifest.First * PageCache.PageSize)
        {
            // The process that created this empty store can have stopped before its directory entry was durable.
            barrier.SyncDirectory(Path.GetDirectoryName(path)!);
        }

        var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous | FileOptions.RandomAccess);
        Clean(path);
        return file;
    }

    /// <summary>Writes a complete empty store and gives it its name in one step.</summary>
    /// <param name="path">Absolute store path.</param>
    /// <param name="staged">Unpublished file.</param>
    /// <param name="columns">Validated schema width.</param>
    /// <param name="barrier">Forces the file and its directory entry to stable storage.</param>
    /// <exception cref="IOException">The store could not be written, published or made durable.</exception>
    internal static void Create(string path, string staged, int columns, StorageBarrier barrier)
    {
        try
        {
            using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1))
            {
                _ = PageManifest.Create(file, columns);
            }

            barrier.Publish(staged, path, overwrite: false);
        }
        catch (IOException) when (File.Exists(staged) && File.Exists(path))
        {
            // The rename did not happen. Another process published the store first. The staged file is removed below, and the caller opens the published one.
        }
        finally
        {
            File.Delete(staged);
        }
    }

    /// <summary>Removes staged stores of terminated processes. The caller holds the published store, so no staged file can replace it.</summary>
    /// <param name="path">Absolute store path.</param>
    private static void Clean(string path)
    {
        const int identifier = 32;
        var prefix = $"{Path.GetFileName(path)}.";
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(path)!, $"*{Staged}", options))
        {
            var name = Path.GetFileName(file.AsSpan());
            if (name.Length == prefix.Length + identifier + Staged.Length
                && name.StartsWith(prefix, StringComparison.Ordinal)
                && !name.Slice(prefix.Length, identifier).ContainsAnyExcept(Digits))
            {
                Discard(file);
            }
        }
    }

    /// <summary>Deletes a file that no process has open.</summary>
    /// <param name="file">Staged file.</param>
    private static void Discard(string file)
    {
        try
        {
            File.OpenHandle(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose).Dispose();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The next open tries again.
        }
    }
}
