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
        var columns = CountFileMetadataLeaves(metadata);
        var groups = ReadList(metadata, ReadValue4);
        if (version is <= 0 or > int.MaxValue || rows < 0)
        {
            throw new FormatException("Invalid file metadata counts or version.");
        }

        ValidateFileMetadataGroups(groups, rows, columns);

        return new((int)version, rows, groups.Count, metadata.ContainsKey(ReadValue6) ? ReadText(metadata, ReadValue6) : null, columns);
    }

    /// <summary>Validates the preorder schema and counts physical leaves.</summary>
    /// <param name="metadata">The compact file metadata.</param>
    /// <returns>The physical column count.</returns>
    /// <exception cref="FormatException">The schema is malformed.</exception>
    private static int CountFileMetadataLeaves(Dictionary<int, object> metadata)
    {
        const int maximumDepth = 64;
        var schema = ReadList(metadata, ReadValue2);
        if (schema.Count is < ReadValue2 or > ReadMaximumSchemaElements)
        {
            throw new FormatException("Invalid schema size.");
        }

        var remaining = new Stack<long>();
        remaining.Push(1);
        var leaves = 0;
        for (var index = 0; index < schema.Count; index++)
        {
            while (remaining.Count > 0 && remaining.Peek() == 0)
            {
                _ = remaining.Pop();
            }

            if (remaining.Count == 0 || remaining.Count > maximumDepth)
            {
                throw new FormatException("Invalid schema structure or depth.");
            }

            remaining.Push(remaining.Pop() - 1);
            ValidateSchemaReferenceAnnotation(schema, index);
            leaves += CountFileMetadataElement(ReadStruct(schema[index]), index, schema.Count, remaining);
        }

        foreach (var count in remaining)
        {
            if (count != 0)
            {
                throw new FormatException("Incomplete schema group.");
            }
        }

        return leaves;
    }

    /// <summary>Validates a single schema element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="index">Its preorder index.</param>
    /// <param name="size">The schema size.</param>
    /// <param name="remaining">Outstanding child counts.</param>
    /// <returns>One for a leaf, zero for a group.</returns>
    /// <exception cref="FormatException">The element is malformed.</exception>
    private static int CountFileMetadataElement(Dictionary<int, object> element, int index, int size, Stack<long> remaining)
    {
        const int maximumPhysicalType = 7;
        if (element.ContainsKey(1))
        {
            if (index == 0 || element.ContainsKey(ReadValue5) || ReadNumber(element, 1) is < 0 or > maximumPhysicalType)
            {
                throw new FormatException("Invalid physical schema leaf.");
            }

            return 1;
        }

        var children = ReadNumber(element, ReadValue5);
        if (children <= 0 || children > size - index - 1)
        {
            throw new FormatException("Invalid schema group child count.");
        }

        remaining.Push(children);
        return 0;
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
