// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>The result of an undo.</summary>
/// <param name="Restored">Restored rows, or zero when there are conflicts.</param>
/// <param name="Conflicts">Rows that were changed again. Nothing is restored when there is one.</param>
internal sealed record UndoOutcome(long Restored, IReadOnlyList<UndoConflict> Conflicts);
