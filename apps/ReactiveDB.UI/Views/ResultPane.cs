// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;

namespace ReactiveDB.UI.Views;

/// <summary>Another view of a finished result, offered beside the grid.</summary>
/// <param name="Title">Short name, such as Chart.</param>
/// <param name="Applies">Tells whether the view can show a result.</param>
/// <param name="Create">Creates the view when it is selected. A view that implements <see cref="IDisposable"/> is disposed when it is removed.</param>
internal sealed record ResultPane(string Title, Func<ResultContext, bool> Applies, Func<ResultContext, Control> Create)
{
    /// <summary>Gets the action that shows the rows of a repeated query in the present view, so that the user can go on in it, or null for a view that is created again.</summary>
    internal Action<Control, ResultContext>? Update { get; init; }
}
