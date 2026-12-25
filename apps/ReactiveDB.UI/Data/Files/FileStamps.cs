// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files.Lake;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Sizes and times of files, which tell cheaply whether they have changed. No file is opened.</summary>
internal sealed class FileStamps
{
    /// <summary>Size and time by full path. Lake tables use the size and time of their history.</summary>
    private readonly Dictionary<string, (long Size, DateTime Time)> _stamps = [];

    /// <summary>Initializes a new instance of the <see cref="FileStamps"/> class.</summary>
    private FileStamps()
    {
    }

    /// <summary>Reads the stamps of a file, a lake table, or the data files below a directory.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The stamps.</returns>
    internal static FileStamps Read(string path, CancellationToken cancellationToken)
    {
        var stamps = new FileStamps();
        if (!Directory.Exists(path))
        {
            stamps.Add(path);
            return stamps;
        }

        var scan = new FileScan(path);
        scan.Run(cancellationToken);
        foreach (var file in scan.Files)
        {
            stamps.Add(file);
        }

        foreach (var table in scan.Tables)
        {
            stamps.AddTable(table);
        }

        return stamps;
    }

    /// <summary>Reports whether a file or table is the same as before.</summary>
    /// <param name="before">Earlier stamps.</param>
    /// <param name="path">Full path. The metadata file of an Iceberg table stands for the table.</param>
    /// <returns>Whether it has not changed.</returns>
    internal bool IsSame(FileStamps before, string path) =>
        _stamps.TryGetValue(path, out var stamp) && before._stamps.TryGetValue(path, out var old) && stamp == old;

    /// <summary>Compares with earlier stamps.</summary>
    /// <param name="before">Earlier stamps.</param>
    /// <returns>The differences.</returns>
    internal FileChanges Compare(FileStamps before)
    {
        var (added, changed) = (0, 0);
        foreach (var (path, stamp) in _stamps)
        {
            if (!before._stamps.TryGetValue(path, out var old))
            {
                added++;
            }
            else if (old != stamp)
            {
                changed++;
            }
        }

        var removed = before._stamps.Count - (_stamps.Count - added);
        return added + changed + removed == 0 ? FileChanges.None : new(added, removed, changed);
    }

    /// <summary>Adds a file. A file that disappears meanwhile counts as removed.</summary>
    /// <param name="path">Full path.</param>
    private void Add(string path)
    {
        var file = new FileInfo(path);
        if (file.Exists)
        {
            _stamps[path] = (file.Length, file.LastWriteTimeUtc);
        }
    }

    /// <summary>Adds a lake table.</summary>
    /// <param name="directory">Full path.</param>
    private void AddTable(string directory)
    {
        var history = Path.Combine(directory, DeltaLog.Folder);
        history = Directory.Exists(history) ? history : Path.Combine(directory, "metadata");
        if (!Directory.Exists(history))
        {
            // The table was removed or moved meanwhile, which the next check notices.
            return;
        }

        var (count, latest) = (0L, DateTime.MinValue);
        foreach (var file in Directory.EnumerateFiles(history, "*.json"))
        {
            count++;
            var time = File.GetLastWriteTimeUtc(file);
            latest = time > latest ? time : latest;
        }

        _stamps[directory] = (count, latest);
    }
}
