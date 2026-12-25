// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A schema, sequence, routine or trigger while it is created or changed. Tables and views use <see cref="TableModel"/>.</summary>
/// <param name="Item">Catalog entry. A trigger names its table as the owner.</param>
internal sealed record SchemaObject(CatalogItem Item)
{
    /// <summary>Gets the options of a sequence.</summary>
    internal SequenceModel? Sequence { get; init; }

    /// <summary>Gets a function made of SQL only.</summary>
    internal RoutineModel? Routine { get; init; }

    /// <summary>Gets the complete CREATE statement of a routine or trigger written in the language of the source.</summary>
    internal string? Definition { get; init; }
}
