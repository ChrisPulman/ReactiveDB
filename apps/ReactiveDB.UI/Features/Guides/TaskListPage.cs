// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Guides;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Lists the tasks that a source can perform, together with saved questions.</summary>
internal sealed class TaskListPage : IPage
{
    /// <summary>Tab text.</summary>
    internal const string Name = "Guided tasks";

    /// <summary>Tasks and questions.</summary>
    private readonly SearchList _list;

    /// <summary>Initializes a new instance of the <see cref="TaskListPage"/> class.</summary>
    /// <param name="session">Source.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="item">Table or view for the tasks, or null.</param>
    /// <param name="entries">Reads the tasks and questions.</param>
    internal TaskListPage(IDataSession session, string key, CatalogItem? item, Func<IReadOnlyList<GuideEntry>> entries)
    {
        Session = session;
        Key = key;
        Item = item;
        Title = new(new(item is null ? Name : $"{Name} for {item.Name}", session.Name));
        _list = GuideList.Create(entries);
    }

    /// <inheritdoc/>
    public Control View => _list;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session { get; }

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public CatalogItem? Item { get; }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        Title.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _list.FocusSearch();

    /// <summary>Reads the tasks and questions again.</summary>
    /// <param name="deleted">What identifies the entry that the user has deleted, or null. The next one is selected then.</param>
    internal void Refresh(object? deleted)
    {
        if (deleted is not null)
        {
            _list.Leave(deleted);
        }

        _list.Refresh();
    }

    /// <summary>Shows every entry for a new search.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Restart() => _list.Restart();
}
