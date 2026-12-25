// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Counts the files of each partition.</summary>
internal sealed class PartitionSizes
{
    /// <summary>Number and size of files by partition.</summary>
    private readonly OrderedDictionary<string, (long Files, long Bytes)> _partitions = new(StringComparer.Ordinal);

    /// <summary>Adds one file.</summary>
    /// <param name="partition">Partition, or an empty string for a file without one.</param>
    /// <param name="bytes">Size.</param>
    internal void Add(string partition, long bytes)
    {
        if (partition.Length == 0)
        {
            return;
        }

        var (files, size) = _partitions.GetValueOrDefault(partition);
        _partitions[partition] = (files + 1, size + bytes);
    }

    /// <summary>Lists the partitions.</summary>
    /// <returns>One list, or none when the files have no partitions.</returns>
    internal IReadOnlyList<FileList> Lists()
    {
        if (_partitions.Count == 0)
        {
            return [];
        }

        var rows = new object?[_partitions.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var (name, (files, bytes)) = _partitions.GetAt(index);
            rows[index] = [name, files, bytes];
        }

        return [new("Partitions", ["Partition", "Files", "Bytes"], rows)];
    }
}
