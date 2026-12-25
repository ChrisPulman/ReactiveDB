// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A row that was changed again after the change to undo.</summary>
/// <param name="Table">Table.</param>
/// <param name="Change">What the undo would have done.</param>
/// <param name="Current">Present values, or null when the row no longer exists.</param>
internal sealed record UndoConflict(TableModel Table, RowChange Change, object?[]? Current);
