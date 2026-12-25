// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Downloads files of a bucket to a folder that gets its name at the end. Dispose it to remove everything that was not kept.</summary>
/// <param name="place">Bucket.</param>
/// <param name="files">Chosen files.</param>
/// <param name="folder">New folder.</param>
internal sealed class BucketDownload(BucketAddress place, IReadOnlyList<BucketFile> files, string folder) : IAsyncDisposable
{
    /// <summary>Files that are downloaded at the same time.</summary>
    private const int Together = 4;

    /// <summary>Failures without a success after which the rest is not tried.</summary>
    private const int Hopeless = 8;

    /// <summary>Folder with the incomplete download.</summary>
    private readonly string _partial = BackupFiles.PartialOf(folder);

    /// <summary>Files that could not be downloaded.</summary>
    private readonly ConcurrentQueue<BucketFailure> _failures = new();

    /// <summary>Relative paths of complete files.</summary>
    private readonly ConcurrentQueue<string> _complete = new();

    /// <summary>Gets the files that could not be downloaded.</summary>
    internal IReadOnlyCollection<BucketFailure> Failures => _failures;

    /// <summary>Gets the number of complete files.</summary>
    internal int Count => _complete.Count;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await Task.Run(Remove).ConfigureAwait(false);

    /// <summary>Downloads the files. The failure of one file does not stop the others.</summary>
    /// <param name="progress">Receives the bytes.</param>
    /// <param name="cancellationToken">Stops the download.</param>
    /// <returns>Completion of all files.</returns>
    /// <exception cref="InputException">No file could be downloaded.</exception>
    /// <exception cref="IOException">The files cannot be written.</exception>
    internal async Task RunAsync(IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var names = new LocalNames();
        long total = 0;
        var work = new List<(BucketFile File, string Path)>(files.Count);
        foreach (var file in files)
        {
            total += file.Length;
            work.Add((file, names.Add(file.Name)));
        }

        _ = Directory.CreateDirectory(_partial);
        var received = new ByteProgress(progress, total);
        var options = new ParallelOptions { MaxDegreeOfParallelism = Together, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(work, options, async (item, token) => await SaveAsync(item.File, item.Path, received, token).ConfigureAwait(false)).ConfigureAwait(false);
        if (_complete.IsEmpty && _failures.TryPeek(out var first))
        {
            throw new InputException(files.Count == 1 ? first.Reason : $"None of the {files.Count:N0} files could be downloaded. {first.Reason}");
        }
    }

    /// <summary>Gives the folder its final name.</summary>
    /// <returns>The paths to open: the folder when it has data files, and every database.</returns>
    /// <exception cref="IOException">Another folder has this name meanwhile.</exception>
    internal async Task<IReadOnlyList<string>> FinishAsync()
    {
        await AtomicFile.MoveAsync(_partial, folder, Directory.Move).ConfigureAwait(false);
        var paths = new List<string>();
        foreach (var path in _complete)
        {
            if (WebFormats.IsDatabase(path))
            {
                paths.Add(Path.Combine(folder, path));
            }
        }

        if (paths.Count != _complete.Count)
        {
            paths.Insert(0, folder);
        }

        return paths;
    }

    /// <summary>Opens the version of a file that was listed.</summary>
    /// <param name="file">File.</param>
    /// <param name="latest">Its address.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The version.</returns>
    /// <exception cref="InputException">The file was changed after it was listed, or cannot be read.</exception>
    private static async Task<HttpObject> OpenAsync(BucketFile file, WebSource latest, CancellationToken cancellationToken)
    {
        try
        {
            return await file.Entry.OpenAsync(latest.Address, Math.Max(1, file.Length), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            _ = await latest.OpenAsync(cancellationToken).ConfigureAwait(false);
            throw new InputException("The file was changed after it was listed. List the files again to get the new version.");
        }
    }

    /// <summary>Removes the incomplete folder.</summary>
    private void Remove()
    {
        try
        {
            if (Directory.Exists(_partial))
            {
                Directory.Delete(_partial, true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The failure that ended the download says more than this one, for example that the drive is gone.
        }
    }

    /// <summary>Downloads one file.</summary>
    /// <param name="file">File.</param>
    /// <param name="path">Relative path.</param>
    /// <param name="received">Receives the bytes.</param>
    /// <param name="cancellationToken">Stops the download.</param>
    /// <returns>Completion of the file.</returns>
    private async Task SaveAsync(BucketFile file, string path, ByteProgress received, CancellationToken cancellationToken)
    {
        if (_complete.IsEmpty && _failures.Count >= Hopeless)
        {
            _failures.Enqueue(new(file.Name, "Not tried after the other failures."));
            return;
        }

        var full = Path.Combine(_partial, path);
        try
        {
            var latest = new WebSource(WebAddress.OfObject(place.Bucket, file.Entry.Key), null, long.MaxValue);
            var version = await OpenAsync(file, latest, cancellationToken).ConfigureAwait(false);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await WebDownload.CopyAsync(new(version, latest.OpenAsync), full, received, cancellationToken).ConfigureAwait(false);
            _complete.Enqueue(path);
        }
        catch (InputException problem)
        {
            WebDownload.Remove(full);
            _failures.Enqueue(new(file.Name, problem.Message));
        }
    }
}
