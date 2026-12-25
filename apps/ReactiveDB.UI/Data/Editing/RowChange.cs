// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>One pending change to a table.</summary>
/// <param name="Kind">Change.</param>
/// <param name="Original">Values as they were read, in the column order of the table model, or null for a new row.</param>
/// <param name="Values">New values by column name. A column that is absent keeps its value, or receives its default in a new row.</param>
internal sealed record RowChange(RowChangeKind Kind, object?[]? Original, IReadOnlyDictionary<string, object?> Values);
