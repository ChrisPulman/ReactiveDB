// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Numbers of unsaved changes.</summary>
/// <param name="Added">New rows.</param>
/// <param name="Changed">Rows with other values.</param>
/// <param name="Deleted">Rows to remove.</param>
/// <param name="Invalid">Rows with a value that cannot be stored.</param>
internal readonly record struct EditSummary(int Added, int Changed, int Deleted, int Invalid)
{
    /// <summary>Gets the number of rows to save.</summary>
    internal int Total => Added + Changed + Deleted;
}
