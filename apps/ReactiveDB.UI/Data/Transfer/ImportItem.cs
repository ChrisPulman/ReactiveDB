// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Rows that can be selected in an import: a file, a worksheet, or several files read as one table.</summary>
/// <param name="Name">Name shown to the user, which also suggests the table name.</param>
/// <param name="Detail">Format of the rows.</param>
/// <param name="OpenAsync">Reads the first rows.</param>
internal sealed record ImportItem(string Name, string Detail, Func<ImportReading, CancellationToken, Task<RawRows>> OpenAsync)
{
    /// <summary>Gets the detected options of a text file, or null for other formats.</summary>
    internal TextOptions? Text { get; init; }

    /// <summary>Gets a value indicating whether a range of cells can be selected.</summary>
    internal bool HasRange { get; init; }

    /// <summary>Gets a value indicating whether the rows are a part of another item, such as a table on a worksheet.</summary>
    internal bool IsPart { get; init; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}
