// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views;

/// <summary>The place where a context menu was requested.</summary>
/// <param name="Kind">Part of the grid.</param>
/// <param name="Row">Row, or -1 for a header.</param>
/// <param name="Column">Column of the result, or -1 for a row.</param>
/// <param name="Range">Selected cells. Its columns are positions, which <see cref="ResultGrid.SelectedColumns"/> translates.</param>
internal readonly record struct GridTarget(GridTargetKind Kind, int Row, int Column, GridRange Range);
