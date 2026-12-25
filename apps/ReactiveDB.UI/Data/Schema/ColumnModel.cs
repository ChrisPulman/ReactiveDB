// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A column definition.</summary>
/// <param name="Name">Exact name.</param>
/// <param name="Type">Declared type in the dialect of its source, or an empty string when unknown.</param>
/// <param name="Required">Whether missing values are rejected.</param>
/// <param name="Default">Default expression as SQL, or null.</param>
/// <param name="IsIdentity">Whether the source assigns the value.</param>
/// <param name="Computed">Expression of a computed column, or null.</param>
/// <param name="Original">Name in the stored table while a definition is being edited, or null for a new column.</param>
internal sealed record ColumnModel(
    string Name,
    string Type,
    bool Required = false,
    string? Default = null,
    bool IsIdentity = false,
    string? Computed = null,
    string? Original = null)
{
    /// <summary>Type of SQL Server whose values change with every change of a row.</summary>
    internal const string RowVersion = "rowversion";

    /// <summary>Gets a value indicating whether the source writes every value, so that no statement can name another one.</summary>
    internal bool IsWritten => Computed is not null || Type is RowVersion;

    /// <summary>Gets the description stored with the column, or null.</summary>
    internal string? Comment { get; init; }

    /// <summary>Gets the type of the stored values when <see cref="Type"/> only names it, or null. The type of a list of words is <c>enum('first','second')</c>.</summary>
    internal string? Storage { get; init; }
}
