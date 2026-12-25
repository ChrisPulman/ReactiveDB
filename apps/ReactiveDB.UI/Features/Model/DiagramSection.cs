// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Model;

/// <summary>The relations of a table on its page.</summary>
/// <param name="pane">Diagram.</param>
internal sealed class DiagramSection(DiagramPane pane) : ISection
{
    /// <inheritdoc/>
    public Control View => pane;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => pane.Areas;

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        pane.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => pane.FocusCanvas();

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        if (isVisible)
        {
            pane.Refresh();
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool HandleKey(Key key, KeyModifiers modifiers) => pane.HandleKey(key, modifiers);
}
