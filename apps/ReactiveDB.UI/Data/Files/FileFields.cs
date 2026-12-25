// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Chosen columns and nested fields of a Parquet or ORC file.</summary>
/// <param name="Paths">Names from the column down to the field, in the order of the result.</param>
/// <param name="Ids">Field identifiers by result name, which find columns that were renamed, or null to use the names.</param>
internal sealed record FileFields(string[][] Paths, IReadOnlyDictionary<string, int>? Ids = null)
{
    /// <summary>Gets a value indicating whether a field inside a column was chosen.</summary>
    internal bool IsNested => Array.Exists(Paths, static path => path.Length > 1);
}
