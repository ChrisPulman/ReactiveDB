// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Tables;

/// <summary>A condition as the user chose it, so that it can be shown and changed again.</summary>
/// <param name="Column">Column.</param>
/// <param name="Operator">Chosen comparison.</param>
/// <param name="Inputs">Typed texts, or the texts of the cells from which the condition was made.</param>
/// <param name="Filter">What the source evaluates. It can differ from the choice, for example when a day covers many times.</param>
internal sealed record FilterCondition(ColumnModel Column, FilterOperator Operator, IReadOnlyList<string> Inputs, ColumnFilter Filter);
