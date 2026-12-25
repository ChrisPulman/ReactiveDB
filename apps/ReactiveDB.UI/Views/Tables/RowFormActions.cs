// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Tables;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>What the form of a row delegates to its owner.</summary>
/// <param name="Move">Shows another row, by its distance from the present one.</param>
/// <param name="Expand">Opens the value of a row and column in a larger window.</param>
/// <param name="LookUp">Chooses the row to which a row and column refer.</param>
/// <param name="Links">Lists the rows that are related to a row.</param>
/// <param name="Follow">Opens related rows.</param>
/// <param name="Close">Closes the form.</param>
/// <param name="Report">Shows a message.</param>
internal sealed record RowFormActions(
    Action<int> Move,
    Action<int, int> Expand,
    Action<int, int> LookUp,
    Func<int, IReadOnlyList<RowLink>> Links,
    Action<RowLink> Follow,
    Action Close,
    Action<string> Report);
