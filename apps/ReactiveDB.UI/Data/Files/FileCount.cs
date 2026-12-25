// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads the number of rows that some formats store.</summary>
internal static class FileCount
{
    /// <summary>Reads the number of rows without reading the rows.</summary>
    /// <param name="origin">Files.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The number, or null when the format does not store it or the file is damaged, which a query reports in detail.</returns>
    internal static async Task<long?> ReadAsync(FileOrigin origin, CancellationToken cancellationToken)
    {
        if (origin.Kind is not (FileKind.Parquet or FileKind.Orc))
        {
            return null;
        }

        var total = 0L;
        try
        {
            foreach (var path in origin.Files.Count == 0 ? [origin.Path] : origin.Files)
            {
                total += await CountAsync(origin.Kind, path, cancellationToken).ConfigureAwait(false);
            }

            return total;
        }
        catch (Exception error) when (error is FormatException or InvalidDataException or IOException or NotSupportedException or OverflowException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Reads the number of rows of one file.</summary>
    /// <param name="kind">Format.</param>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The number.</returns>
    private static async Task<long> CountAsync(FileKind kind, string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        return kind is FileKind.Orc
            ? checked((long)(await OrcFile.ReadMetadataAsync(stream, cancellationToken).ConfigureAwait(false)).RowCount)
            : (await Parquet.ReadFileMetadataAsync(stream, cancellationToken).ConfigureAwait(false)).RowCount;
    }
}
