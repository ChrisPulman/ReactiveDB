// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Links;

/// <summary>A button above a list that acts on the list or on its selected row.</summary>
/// <param name="Text">Verb and object.</param>
/// <param name="Tip">Explanation.</param>
/// <param name="Run">Action with the selected row, or -1 when nothing is selected.</param>
internal sealed record LinkAction(string Text, string Tip, Action<int> Run)
{
    /// <summary>Gets a function that tells whether the action applies to a row, or null when it needs no row.</summary>
    internal Func<int, bool>? Applies { get; init; }

    /// <summary>Gets the text for a row, or null when it is always the same.</summary>
    internal Func<int, string>? TextFor { get; init; }

    /// <summary>Gets a value indicating whether Enter and a double-click run the action.</summary>
    internal bool IsDefault { get; init; }

    /// <summary>Gets a value indicating whether the Delete key runs the action.</summary>
    internal bool IsRemoval { get; init; }

    /// <summary>Reports whether the action can run now.</summary>
    /// <param name="row">Selected row, or -1.</param>
    /// <returns>Whether it applies.</returns>
    internal bool IsReady(int row) => Applies is null || (row >= 0 && Applies(row));
}
