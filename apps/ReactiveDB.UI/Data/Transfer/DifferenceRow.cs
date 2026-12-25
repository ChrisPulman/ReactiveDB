// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>A difference as a grid shows it.</summary>
/// <param name="Cells">Shown values.</param>
/// <param name="Changed">Whether the cells differ, or null when only one side has the row.</param>
internal sealed record DifferenceRow(object?[] Cells, bool[]? Changed);
