// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>A column that can be filled with sample data.</summary>
/// <param name="Column">Definition.</param>
/// <param name="Shape">Values that the type holds.</param>
internal sealed record SampleColumn(ColumnModel Column, TypeShape Shape)
{
    /// <summary>Gets the referenced table, or null.</summary>
    internal ForeignKeyModel? Reference { get; init; }

    /// <summary>Gets the name of the referenced table.</summary>
    internal string ReferenceName => Reference?.Target.Name ?? "the other table";

    /// <summary>Gets the position of the reference in the table, which its columns share.</summary>
    internal int ReferenceNumber { get; init; }

    /// <summary>Gets the position of this column in the reference.</summary>
    internal int ReferencePart { get; init; }

    /// <summary>Gets the existing keys of the referenced table in the column order of the reference. A unique column has only those that it does not use yet.</summary>
    internal IReadOnlyList<object?[]> Parents { get; init; } = [];

    /// <summary>Gets the only values of a type that a user of PostgreSQL defined, or null.</summary>
    internal IReadOnlyList<string>? Values { get; init; }

    /// <summary>Gets a value indicating whether no value can appear twice.</summary>
    internal bool IsUnique { get; init; }

    /// <summary>Gets a value indicating whether the source fills the column when it is left out.</summary>
    internal bool IsAutomatic { get; init; }

    /// <summary>Gets a value indicating whether every row needs a value.</summary>
    internal bool IsRequired { get; init; }

    /// <summary>Gets the first number that follows the stored ones.</summary>
    internal long Next { get; init; } = 1;

    /// <summary>Gets the first rule.</summary>
    internal SampleRule Suggestion { get; init; } = new(SampleKind.Default);
}
