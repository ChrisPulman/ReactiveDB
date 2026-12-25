// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>How a relational source carries out schema changes.</summary>
/// <param name="CreateTable">Creates a table with its indexes.</param>
/// <param name="AlterTable">Changes a table from the first definition to the second one.</param>
/// <param name="CreateView">Creates a view.</param>
/// <param name="AlterView">Changes a view from the first definition to the second one.</param>
/// <param name="Create">Creates a schema, sequence, routine or trigger.</param>
/// <param name="Alter">Changes a schema, sequence, routine or trigger from the first definition to the second one.</param>
/// <param name="Drop">Removes an entry.</param>
internal sealed record RelationalDesign(
    Func<TableModel, IReadOnlyList<DesignStep>> CreateTable,
    Func<TableModel, TableModel, IReadOnlyList<DesignStep>> AlterTable,
    Func<TableModel, IReadOnlyList<DesignStep>> CreateView,
    Func<TableModel, TableModel, IReadOnlyList<DesignStep>> AlterView,
    Func<SchemaObject, IReadOnlyList<DesignStep>> Create,
    Func<SchemaObject, SchemaObject, IReadOnlyList<DesignStep>> Alter,
    Func<CatalogItem, DesignStep> Drop)
{
    /// <summary>Gets the form of a script.</summary>
    internal DesignScript Script { get; init; } = DesignScript.Standard;

    /// <summary>Gets the comparison of two definitions of a table.</summary>
    internal required Func<TableModel, TableModel, TableDiff> Compare { get; init; }

    /// <summary>Gets the changes of descriptions.</summary>
    internal Func<TableModel?, TableModel, IReadOnlyList<DesignStep>> Describe { get; init; } = static (_, _) => [];

    /// <summary>Gets the statements that undo an unfinished script.</summary>
    internal IReadOnlyList<string> Recovery { get; init; } = [];
}
