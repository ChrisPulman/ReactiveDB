// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Works with results through the complete application, as a person does.</summary>
internal static class ChartWindow
{
    /// <summary>Opens an empty database in memory.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The source.</returns>
    internal static async Task<NativeSession> OpenAsync(MainView view)
    {
        var session = SourceFactory.CreateMemory(1);
        await view.Shell.Sources.AddAsync(session, null);
        return session;
    }

    /// <summary>Opens an editor and runs a query with the keyboard.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The editor with its result.</returns>
    internal static async Task<QueryView> QueryAsync(MainView view, IDataSession session, string sql)
    {
        view.Shell.OpenEditor!(session, sql, null);
        var editor = Interface.Find<QueryView>(view, static query => query.IsEffectivelyVisible);
        await RunAsync(view, editor);
        return editor;
    }

    /// <summary>Runs the present query.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="editor">Editor.</param>
    /// <returns>A task that completes with the query.</returns>
    internal static async Task RunAsync(MainView view, QueryView editor)
    {
        var earlier = editor.Current;
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => !editor.Bar.IsRunning && !ReferenceEquals(editor.Current, earlier) && editor.Current is { Phase.Value: RunPhase.Completed });
    }

    /// <summary>Selects a view of the result.</summary>
    /// <typeparam name="T">Type of the view.</typeparam>
    /// <param name="view">Main view.</param>
    /// <param name="title">Title of the view.</param>
    /// <returns>The visible view.</returns>
    internal static T Choose<T>(MainView view, string title)
        where T : Control
    {
        Interface.Click(Interface.Find<TabStripItem>(view, item => item.Content as string == title && item.IsEffectivelyVisible));
        return Interface.Find<T>(view, static control => control.IsEffectivelyVisible);
    }
}
