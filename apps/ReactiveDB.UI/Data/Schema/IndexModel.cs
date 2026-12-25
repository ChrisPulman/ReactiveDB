// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>An index that does not belong to a key constraint.</summary>
/// <param name="Name">Index name.</param>
/// <param name="IsUnique">Whether it rejects duplicates.</param>
/// <param name="Parts">Column names or expressions in index order.</param>
/// <param name="Method">Index method or type, or null for the default.</param>
/// <param name="Filter">Condition of a partial index, or null.</param>
/// <param name="Definition">Statement that creates it, or null when the source does not supply one.</param>
internal sealed record IndexModel(
    string Name,
    bool IsUnique,
    IReadOnlyList<string> Parts,
    string? Method = null,
    string? Filter = null,
    string? Definition = null);
