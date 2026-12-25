// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>Lists the files of an Iceberg snapshot, including the files that delete rows.</summary>
internal static class IcebergManifests
{
    /// <summary>Status of an entry that only records a removal.</summary>
    private const long Removed = 2;

    /// <summary>Reads the manifest list and every manifest in it.</summary>
    /// <param name="list">Location of the manifest list.</param>
    /// <param name="files">Confined resolver.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Files in manifest order.</returns>
    internal static async IAsyncEnumerable<IcebergEntry> ReadAsync(
        string list,
        TableFiles files,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var manifests = new List<string>();
        await using (var stream = await files.OpenAsync(list, cancellationToken).ConfigureAwait(false))
        {
            await foreach (var manifest in AvroFile.ReadLogicalAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                manifests.Add(Text(manifest, "manifest_path"));
            }
        }

        foreach (var manifest in manifests)
        {
            await using var stream = await files.OpenAsync(manifest, cancellationToken).ConfigureAwait(false);
            await foreach (var entry in AvroFile.ReadLogicalAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                if (Number(entry, "status") != Removed && entry.GetValueOrDefault("data_file") is IReadOnlyDictionary<string, object?> file)
                {
                    yield return new(
                        Text(file, "file_path"),
                        Text(file, "file_format"),
                        (IcebergContent)(Number(file, "content") ?? 0),
                        Partition(file),
                        Number(file, "record_count") ?? 0,
                        Number(file, "file_size_in_bytes") ?? 0,
                        Number(entry, "snapshot_id"));
                }
            }
        }
    }

    /// <summary>Reads text.</summary>
    /// <param name="record">Record.</param>
    /// <param name="name">Field.</param>
    /// <returns>The text, or an empty string.</returns>
    private static string Text(IReadOnlyDictionary<string, object?> record, string name) => record.GetValueOrDefault(name) as string ?? string.Empty;

    /// <summary>Reads a whole number.</summary>
    /// <param name="record">Record.</param>
    /// <param name="name">Field.</param>
    /// <returns>The number, or null.</returns>
    private static long? Number(IReadOnlyDictionary<string, object?> record, string name) => record.GetValueOrDefault(name) switch
    {
        int value => value,
        long value => value,
        _ => null,
    };

    /// <summary>Writes partition values the way directories name them.</summary>
    /// <param name="file">File record.</param>
    /// <returns>The text, or an empty string.</returns>
    private static string Partition(IReadOnlyDictionary<string, object?> file)
    {
        var parts = new List<string>();
        if (file.GetValueOrDefault("partition") is IReadOnlyDictionary<string, object?> values)
        {
            foreach (var (name, value) in values)
            {
                parts.Add($"{name}={(value is null ? "NULL" : CellText.Format(RowShape.Normalize(value)))}");
            }
        }

        return string.Join('/', parts);
    }
}
