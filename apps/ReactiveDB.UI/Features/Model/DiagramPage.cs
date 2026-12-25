// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Model;

/// <summary>A page with the diagram of a source or schema.</summary>
internal sealed class DiagramPage : IPage
{
    /// <summary>The shown diagram.</summary>
    private readonly DiagramPane _pane;

    /// <summary>Initializes a new instance of the <see cref="DiagramPage"/> class.</summary>
    /// <param name="subject">What the diagram is about.</param>
    internal DiagramPage(DiagramSubject subject)
    {
        _pane = DiagramPane.Create(subject);
        Title = new(new($"Diagram of {subject.Item?.Name ?? subject.Session.Name}", subject.Item is null ? string.Empty : subject.Session.Name));
    }

    /// <inheritdoc/>
    public Control View => _pane;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _pane.Subject.Session;

    /// <inheritdoc/>
    public string Key => _pane.Subject.Key;

    /// <inheritdoc/>
    public CatalogItem? Item => _pane.Canvas.Selected?.Model.Item ?? _pane.Subject.Item;

    /// <inheritdoc/>
    public CatalogItem? Subject => _pane.Subject.Item;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => _pane.Areas;

    /// <summary>Gets the diagram.</summary>
    internal DiagramPane Pane => _pane;

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _pane.Dispose();
        Title.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public void Focus()
    {
        _pane.Refresh();
        _pane.FocusCanvas();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool HandleKey(Key key, KeyModifiers modifiers) => _pane.HandleKey(key, modifiers);
}
