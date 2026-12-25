// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A function, procedure or macro.</summary>
/// <param name="Item">Catalog entry.</param>
/// <param name="Parameters">Parameters in order.</param>
/// <param name="Returns">Result type, or null when it is not declared.</param>
/// <param name="Language">Programming language, or null when it is SQL without a declaration.</param>
/// <param name="Definition">SQL that recreates it, or null when the source hides it.</param>
/// <param name="Note">What the definition cannot show, or null.</param>
internal sealed record RoutineDetails(
    CatalogItem Item,
    IReadOnlyList<ParameterModel> Parameters,
    string? Returns,
    string? Language,
    string? Definition,
    string? Note = null);
