// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>A copy of several tables.</summary>
/// <param name="Source">Source of the tables.</param>
/// <param name="Items">Tables and views.</param>
/// <param name="Target">Destination.</param>
/// <param name="Schema">Schema of the new tables, or null for the default one.</param>
/// <param name="Existing">Treatment of existing tables.</param>
/// <param name="KeepsKeys">Whether keys, references, indexes and constraints are created.</param>
/// <param name="SkipsErrors">Whether rows that do not fit are left out.</param>
internal sealed record CopyPlan(
    IDataSession Source,
    IReadOnlyList<CatalogItem> Items,
    IDataSession Target,
    string? Schema,
    ExistingTables Existing,
    bool KeepsKeys,
    bool SkipsErrors);
