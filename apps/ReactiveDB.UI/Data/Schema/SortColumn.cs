// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>One sort key.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Descending">Whether the largest value comes first.</param>
internal sealed record SortColumn(string Column, bool Descending);
