// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>The result of storing pending changes, which are kept completely or not at all.</summary>
/// <param name="Applied">Rows changed, or zero when conflicts prevented the transaction.</param>
/// <param name="Conflicts">Rows changed by another writer.</param>
internal sealed record ApplyOutcome(long Applied, IReadOnlyList<RowConflict> Conflicts)
{
    /// <summary>Gets the stored key of each new row in the order of the changes. A key is null when the source did not report it.</summary>
    internal IReadOnlyList<object?[]?> InsertedKeys { get; init; } = [];
}
