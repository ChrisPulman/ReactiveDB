// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>What a source considers equal and what it can change in place.</summary>
/// <param name="Source">Product name for messages.</param>
/// <param name="Names">Column name comparison.</param>
/// <param name="Column">Formats a column name inside expressions.</param>
/// <param name="Relation">Identifies a table, so that names of the same table are equal.</param>
/// <param name="SameType">Compares two declared types.</param>
internal sealed record DiffRules(
    string Source,
    StringComparer Names,
    Func<string, string> Column,
    Func<CatalogItem, string> Relation,
    Func<string, string, bool> SameType)
{
    /// <summary>Gets a value indicating whether primary key columns always reject missing values.</summary>
    internal bool RequiresKeyColumns { get; init; } = true;

    /// <summary>Gets a value indicating whether columns that number their rows always reject missing values.</summary>
    internal bool RequiresNumbered { get; init; }

    /// <summary>Gets a value indicating whether the requirement of a primary key column comes and goes with the key.</summary>
    internal bool KeyOwnsRequirement { get; init; }

    /// <summary>Gets a value indicating whether columns can be moved.</summary>
    internal bool MovesColumns { get; init; }

    /// <summary>Gets a value indicating whether a new column can be added between others.</summary>
    internal bool AddsInPlace { get; init; }

    /// <summary>Gets a value indicating whether a computed column can become an ordinary one and keep its values.</summary>
    internal bool KeepsComputed { get; init; }

    /// <summary>Gets the function that reports whether two types can be the two sides of a reference, or null when the source converts them.</summary>
    internal Func<string, string, bool>? Refers { get; init; }

    /// <summary>Gets a value indicating whether references are removed while the type of their columns changes.</summary>
    internal bool LocksReferences { get; init; }

    /// <summary>Gets a value indicating whether references are removed while the key that they point to is replaced.</summary>
    internal bool LocksTargets { get; init; }

    /// <summary>Gets a value indicating whether references are removed while the index on their own columns is replaced.</summary>
    internal bool LocksIndexes { get; init; }

    /// <summary>Gets a value indicating whether keys, checks and indexes are removed while their columns change.</summary>
    internal bool LocksColumns { get; init; }

    /// <summary>Gets a value indicating whether the type of a computed column follows from its formula, and its requirement belongs to the formula.</summary>
    internal bool DerivesComputed { get; init; }

    /// <summary>Gets a value indicating whether computed columns are removed while the type of the columns that they use changes.</summary>
    internal bool LocksComputed { get; init; }

    /// <summary>Gets a value indicating whether checks, computed columns and index conditions are removed while their columns are renamed.</summary>
    internal bool LocksNames { get; init; }

    /// <summary>Gets the name of the default index method.</summary>
    internal string DefaultMethod { get; init; } = "BTREE";

    /// <summary>Gets the parts that can be renamed. Others are removed and added again.</summary>
    internal IReadOnlyList<TableChangeKind> Renames { get; init; } = [];

    /// <summary>Gets the function that recognizes a constraint name that the source generated, given the name and its table.</summary>
    internal Func<string, string, bool> IsGenerated { get; init; } = static (_, _) => false;
}
