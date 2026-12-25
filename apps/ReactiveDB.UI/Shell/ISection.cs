// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;

namespace ReactiveDB.UI.Shell;

/// <summary>One part of a page about a table or a source, such as its rows or its structure.</summary>
internal interface ISection : IAsyncDisposable
{
    /// <summary>Gets the content. The same control is returned every time.</summary>
    Control View { get; }

    /// <summary>Gets a value indicating whether the section holds work that is not saved. Call <see cref="SectionContext.Update"/> after it changed.</summary>
    bool IsChanged => false;

    /// <summary>Gets the areas visited by F6.</summary>
    IReadOnlyList<Control> Areas => [View];

    /// <summary>Moves the keyboard to the main control. The view is already visible.</summary>
    void Focus();

    /// <summary>Tells the section that it became visible or was hidden, so that a hidden one can stop working.</summary>
    /// <param name="isVisible">Whether the user can see it.</param>
    void Show(bool isVisible)
    {
        // Most sections work the same way when they are hidden.
    }

    /// <summary>Handles a shortcut that the focused control did not use.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether the section used the keys.</returns>
    bool HandleKey(Key key, KeyModifiers modifiers) => false;

    /// <summary>Decides whether the section can close, asking about unsaved work when necessary. The section is visible while it asks.</summary>
    /// <returns>Whether it can close.</returns>
    ValueTask<bool> CanCloseAsync() => ValueTask.FromResult(true);
}
