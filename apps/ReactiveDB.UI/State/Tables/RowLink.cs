// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Tables;

/// <summary>Leads from a row to related rows of the same or another table.</summary>
/// <param name="Title">Action, such as <c>Go to customers 5</c>.</param>
/// <param name="Item">Table with the related rows.</param>
/// <param name="Conditions">Conditions that only the related rows meet.</param>
internal sealed record RowLink(string Title, CatalogItem Item, IReadOnlyList<FilterCondition> Conditions);
