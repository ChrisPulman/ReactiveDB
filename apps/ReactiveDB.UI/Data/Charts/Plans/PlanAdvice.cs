// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>A change that can make a query faster.</summary>
/// <param name="Table">Table to change.</param>
/// <param name="Columns">Columns of a new index, or an empty list for new statistics.</param>
internal sealed record PlanAdvice(TableModel Table, IReadOnlyList<string> Columns);
