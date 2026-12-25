// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Charts;
using ReactiveDB.UI.Views.Charts;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Charts;

/// <summary>Page with a dashboard. It belongs to no source, because its tiles can use several.</summary>
internal sealed class DashboardPage : IPage
{
    /// <summary>Kind of the page in its key.</summary>
    internal const string Kind = "dashboard";

    /// <summary>Stored dashboards.</summary>
    private readonly DashboardStore _store;

    /// <summary>Initializes a new instance of the <see cref="DashboardPage"/> class.</summary>
    /// <param name="key">Page identity.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <param name="board">Content.</param>
    private DashboardPage(string key, DashboardStore store, DashboardView board)
    {
        Key = key;
        _store = store;
        Board = board;
        Title = new(new(board.Dashboard.Name, string.Empty));
    }

    /// <inheritdoc/>
    public Control View => Board;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession? Session => null;

    /// <inheritdoc/>
    public string Key { get; }

    /// <summary>Gets the content.</summary>
    internal DashboardView Board { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Board.DisposeAsync();
        await _store.FlushAsync();
        Title.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => Board.FocusTiles();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers) => modifiers is KeyModifiers.None && Board.HandleKey(key);

    /// <summary>Opens a dashboard.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <param name="name">Name of the dashboard.</param>
    /// <returns>The page.</returns>
    internal static DashboardPage Open(AppShell shell, DashboardStore store, string name)
    {
        store.Use(name);
        var key = $"{Kind}|{name.ToLowerInvariant()}";
        return shell.Pages.Open(key, () => new DashboardPage(key, store, DashboardView.Create(shell, store, name, other => _ = Open(shell, store, other))));
    }
}
