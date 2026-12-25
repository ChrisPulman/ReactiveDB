// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A row of an <see cref="EditBuffer"/> that stays the same when the rows are read again and move to other positions.</summary>
/// <param name="Index">Position when the row was chosen.</param>
/// <param name="Key">Key of a stored row, or an empty key for a new one.</param>
/// <param name="Values">Values of a stored row, or null for a new one.</param>
/// <param name="Added">Position among the new rows, or a negative number for a stored row.</param>
internal sealed record EditRow(int Index, RowKey Key, object?[]? Values, int Added)
{
    /// <summary>Reports whether another choice is the same row.</summary>
    /// <param name="other">Other row, or null.</param>
    /// <returns>Whether changes would reach the same row.</returns>
    internal bool IsSame(EditRow? other) => other is not null && other.Added == Added && other.Key.Equals(Key);
}
