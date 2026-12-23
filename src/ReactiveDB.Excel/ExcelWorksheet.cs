// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a worksheet whose rows are enumerated when its turn is reached.</summary>
/// <param name="Name">Unique worksheet display name.</param>
/// <param name="Rows">Ordered source of cell arrays.</param>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed record ExcelWorksheet(string Name, IAsyncEnumerable<object?[]> Rows)
{
    /// <summary>Gets the optional structured table to write on this worksheet.</summary>
    public ExcelTableOptions? Table { get; init; }
}
