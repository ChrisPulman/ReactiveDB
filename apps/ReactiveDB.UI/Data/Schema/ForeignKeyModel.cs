// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A reference to another table.</summary>
/// <param name="Name">Constraint name, or null.</param>
/// <param name="Columns">Referencing columns.</param>
/// <param name="Target">Referenced table.</param>
/// <param name="TargetColumns">Referenced columns in the same order.</param>
/// <param name="OnDelete">Delete action as SQL, or null for the default.</param>
/// <param name="OnUpdate">Update action as SQL, or null for the default.</param>
internal sealed record ForeignKeyModel(
    string? Name,
    IReadOnlyList<string> Columns,
    CatalogItem Target,
    IReadOnlyList<string> TargetColumns,
    string? OnDelete = null,
    string? OnUpdate = null);
