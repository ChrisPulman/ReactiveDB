// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>The application with one editor over a prepared source.</summary>
/// <param name="View">Main view.</param>
/// <param name="Page">Editor page.</param>
internal sealed record QueryWindow(MainView View, QueryPage Page)
{
    /// <summary>Name of the source without a server.</summary>
    internal const string Native = "ReactiveDB";

    /// <summary>Gets the editor and results.</summary>
    internal QueryView Query => Page.Query;

    /// <summary>Gets the shared parts of the application.</summary>
    internal AppShell Shell => View.Shell;

    /// <summary>Gets a value indicating whether the latest script ended and the window shows its outcome.</summary>
    internal bool IsFinished => Query is { Bar.IsRunning: false, Current.Phase.Value: not RunPhase.Running } && !Shell.Dialogs.IsOpen;

    /// <summary>Lists every kind of source with SQL that is available.</summary>
    /// <returns>Adapter names.</returns>
    internal static IEnumerable<string> Sources() => [Native, .. Servers.All()];

    /// <summary>Runs a check with an editor over a new ReactiveDB database in memory.</summary>
    /// <param name="setup">Script that fills the database.</param>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(string setup, Func<QueryWindow, Task> check) => RunAsync(Native, setup, check);

    /// <summary>Runs a check with an editor over a prepared source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(IDataSession session, Func<QueryWindow, Task> check) => Interface.RunAsync(view => OpenAsync(view, session, check));

    /// <summary>Runs a check with an editor over an empty source.</summary>
    /// <param name="source">Adapter name.</param>
    /// <param name="setup">Script that fills the source.</param>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task RunAsync(string source, string setup, Func<QueryWindow, Task> check)
    {
        await using var scope = source is Native ? null : await Servers.OpenAsync(source);
        await Interface.RunAsync(async view =>
        {
            var session = scope?.Session ?? await Task.Run<IDataSession>(static () => SourceFactory.CreateMemory(1));
            if (setup.Length != 0)
            {
                _ = await Task.Run(() => session.ExecuteAsync(setup, CancellationToken.None).AsTask());
            }

            await OpenAsync(view, session, check);
        });
    }

    /// <summary>Writes a script and presses a key.</summary>
    /// <param name="sql">Script in the words that the other servers share. A vertical bar marks the caret.</param>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Modifiers.</param>
    internal void Press(string sql, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        sql = ServerSql.For(Page.Session.Adapter, sql);
        var caret = sql.IndexOf('|', StringComparison.Ordinal);
        Page.Sql = caret < 0 ? sql : sql.Remove(caret, 1);
        if (caret >= 0)
        {
            Query.Editor.Buffer.Selection = new(Query.Editor.Buffer.Text.Position(caret));
        }

        Page.Focus();
        Interface.Press(View, key, modifiers);
    }

    /// <summary>Runs a whole script and waits for its outcome.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>The first value of the first row, or null.</returns>
    internal async Task<object?> ExecuteAsync(string sql)
    {
        var earlier = Query.Current;
        Press(sql, PhysicalKey.F5);

        // The script waits when the editor still asks its source for something, for example for the present schema.
        await Interface.UntilAsync(() => !ReferenceEquals(Query.Current, earlier));
        return await FinishAsync();
    }

    /// <summary>Waits for the outcome of a script.</summary>
    /// <returns>The first value of the first row, or null.</returns>
    internal async Task<object?> FinishAsync()
    {
        await Interface.UntilAsync(() => IsFinished);
        return Query.Current!.Rows is { Count: > 0 } rows ? rows.Cell(0, 0) : null;
    }

    /// <summary>Waits for a dialog and clicks a button in it.</summary>
    /// <param name="button">Text of the button.</param>
    /// <returns>Completion of the click.</returns>
    internal async Task AnswerAsync(string button)
    {
        await Interface.UntilAsync(() => Shell.Dialogs.IsOpen);
        Interface.Click(Shell.Dialogs, button);
        await Interface.UntilAsync(() => !Shell.Dialogs.IsOpen);
    }

    /// <summary>Reports whether a text is visible.</summary>
    /// <param name="text">Part of the text.</param>
    /// <returns>Whether a label shows it.</returns>
    internal bool Shows(string text)
    {
        Dispatcher.UIThread.RunJobs();
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(View))
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { } shown } && shown.Contains(text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Opens a source with an editor.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task OpenAsync(MainView view, IDataSession session, Func<QueryWindow, Task> check)
    {
        await view.Shell.Sources.AddAsync(session, null);
        view.Shell.OpenEditor!(session, string.Empty, null);
        Dispatcher.UIThread.RunJobs();
        await check(new(view, (QueryPage)view.Shell.Pages.Current!));
    }
}
