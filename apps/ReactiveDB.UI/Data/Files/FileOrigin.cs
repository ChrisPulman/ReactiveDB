// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files.Lake;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Where the rows of a relation come from, and which of them are read.</summary>
/// <param name="Kind">Format.</param>
/// <param name="Path">Full path of the file, of the first file of a group, of a Delta Lake directory, or of the metadata of an Iceberg table.</param>
internal sealed record FileOrigin(FileKind Kind, string Path)
{
    /// <summary>Gets the full paths of files that are read as one table, or an empty list for one file.</summary>
    internal IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>Gets how the files of a group are combined, or null for one file.</summary>
    internal GroupOptions? Group { get; init; }

    /// <summary>Gets the worksheet, or an empty string.</summary>
    internal string Sheet { get; init; } = string.Empty;

    /// <summary>Gets the cells of a named range, or null for a whole worksheet.</summary>
    internal string? Range { get; init; }

    /// <summary>Gets the name of a table in a workbook, or null for other cells.</summary>
    internal string? Table { get; init; }

    /// <summary>Gets the state of a lake table.</summary>
    internal LakePoint Point { get; init; } = LakePoint.Current;

    /// <summary>Gets the chosen fields, or null for all of them.</summary>
    internal FileFields? Fields { get; init; }

    /// <summary>Gets the Avro schema that rows are converted to, or null for the schema in the file.</summary>
    internal string? Schema { get; init; }

    /// <summary>Gets how the objects of a JSON file become rows.</summary>
    internal JsonLayout Json { get; init; }

    /// <summary>Gets a value indicating whether the user added the relation. It then stays when the directory is read again.</summary>
    internal bool IsAdded { get; init; }

    /// <summary>Gets a value indicating whether the relation is a table with a history.</summary>
    internal bool IsLake => Kind is FileKind.Delta or FileKind.Iceberg;
}
