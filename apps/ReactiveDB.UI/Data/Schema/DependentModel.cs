// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>An entry that refers to another entry.</summary>
/// <param name="Item">Dependent table, view, column, key, check, index, trigger or routine.</param>
/// <param name="Kind">How it refers to the other entry.</param>
/// <param name="Detail">Constraint name, columns or expression that explains the reference, or null.</param>
internal sealed record DependentModel(CatalogItem Item, DependencyKind Kind, string? Detail = null);
