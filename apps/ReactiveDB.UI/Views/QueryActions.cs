// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Actions that an editor delegates to its owner.</summary>
/// <param name="Import">Opens the import dialog.</param>
/// <param name="Export">Exports a query.</param>
/// <param name="Inspect">Shows the name and complete text of a value.</param>
internal sealed record QueryActions(Action Import, Action<QueryView> Export, Action<string, string> Inspect)
{
    /// <summary>Gets the views offered beside the grid of a result.</summary>
    internal IReadOnlyList<ResultPane> Panes { get; init; } = [];

    /// <summary>Gets the function that asks for values and permission before a script runs. It returns null when the script must not run.</summary>
    internal Func<QueryView, QueryScript, Task<QueryScript?>>? Prepare { get; init; }

    /// <summary>Gets the steps of the user, or null when nothing opens late.</summary>
    internal UserSteps? Steps { get; init; }

    /// <summary>Gets the function that creates the storage for the rows of a run.</summary>
    internal Func<ResultStorage>? Storage { get; init; }

    /// <summary>Gets a function that lists further commands for the editor, or null.</summary>
    internal Func<IReadOnlyList<Control>>? Menu { get; init; }
}
