// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads typed file metadata.</summary>
public static partial class Parquet
{
    /// <summary>Reads the compact footer, leaving the caller-owned stream open.</summary>
    /// <param name="source">A readable seekable file stream.</param>
    /// <param name="cancellationToken">Cancels footer reading.</param>
    /// <returns>The validated file metadata.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be read or sought.</exception>
    /// <exception cref="FormatException">The footer is malformed.</exception>
    public static async Task<ParquetFileMetadata> ReadFileMetadataAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        var (metadata, _) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        var version = ReadNumber(metadata, 1);
        var rows = ReadNumber(metadata, ReadValue3);
        var schema = ReadSchema(metadata);
        var groups = ReadList(metadata, ReadValue4);
        if (version is <= 0 or > int.MaxValue || rows < 0)
        {
            throw new FormatException("Invalid file metadata counts or version.");
        }

        ValidateFileMetadataGroups(groups, rows, schema.Count - 1);

        return new((int)version, rows, groups.Count, metadata.ContainsKey(ReadValue6) ? ReadText(metadata, ReadValue6) : null, schema.Count - 1);
    }

    /// <summary>Checks row group counts against the file totals.</summary>
    /// <param name="groups">The row groups.</param>
    /// <param name="rows">The file row count.</param>
    /// <param name="columns">The leaf column count.</param>
    /// <exception cref="FormatException">The counts disagree.</exception>
    private static void ValidateFileMetadataGroups(List<object> groups, long rows, int columns)
    {
        long total = 0;
        foreach (var item in groups)
        {
            var group = ReadStruct(item);
            var count = ReadNumber(group, ReadValue3);
            if (count < 0 || count > rows - total || ReadList(group, 1).Count != columns)
            {
                throw new FormatException("Invalid row group counts.");
            }

            total += count;
        }

        if (total != rows)
        {
            throw new FormatException("Row group counts do not match the file row count.");
        }
    }
}
