// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Shell;

/// <summary>A document in the workspace, such as an editor, a table or a diagram.</summary>
internal interface IPage : IAsyncDisposable
{
    /// <summary>Gets the content. The same control is returned every time.</summary>
    Control View { get; }

    /// <summary>Gets the tab text and its changes. Assign it on the interface thread.</summary>
    StateSignal<PageTitle> Title { get; }

    /// <summary>Gets the data source, or null for a page without one. The page closes together with its source.</summary>
    IDataSession? Session { get; }

    /// <summary>Gets the identity of the content. Opening a key again activates the existing page.</summary>
    string Key { get; }

    /// <summary>Gets the catalog entry that the page shows, so that commands can act on it, or null.</summary>
    CatalogItem? Item => null;

    /// <summary>Gets the catalog entry that the page is about, or null. The page follows its new name and closes together with it.</summary>
    CatalogItem? Subject => Item;

    /// <summary>Gets the areas visited by F6, such as the editor and its results.</summary>
    IReadOnlyList<Control> Areas => [View];

    /// <summary>Moves the keyboard to the main control. The view is already visible.</summary>
    void Focus();

    /// <summary>Handles a page shortcut, such as F5 or Control+S, that the focused control did not use.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether the page used the keys.</returns>
    bool HandleKey(Key key, KeyModifiers modifiers) => false;

    /// <summary>Decides whether the page can close, asking about unsaved work when necessary. The page is active while it asks.</summary>
    /// <returns>Whether the page can close.</returns>
    ValueTask<bool> CanCloseAsync() => ValueTask.FromResult(true);
}
