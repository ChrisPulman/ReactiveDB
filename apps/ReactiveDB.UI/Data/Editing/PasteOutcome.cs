// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>What happened to a block of values written into rows.</summary>
/// <param name="Rows">Rows that received values, including new ones.</param>
/// <param name="Added">New rows.</param>
/// <param name="Invalid">Values that do not fit their column and stay marked.</param>
/// <param name="Skipped">Values left out, because their column cannot be changed or no row or column was left for them.</param>
internal readonly record struct PasteOutcome(int Rows, int Added, int Invalid, int Skipped);
