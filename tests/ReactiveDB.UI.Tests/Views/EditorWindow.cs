// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>A window that contains one editor over a prepared source.</summary>
internal sealed class EditorWindow : IAsyncDisposable
{
    /// <summary>Window width.</summary>
    private const double WindowWidth = 900;

    /// <summary>Window height.</summary>
    private const double WindowHeight = 700;

    /// <summary>Temporary preferences.</summary>
    private readonly SettingsStore _settings = new(null);

    /// <summary>Outcomes of background work.</summary>
    private readonly WorkTracker _work = new();

    /// <summary>Window that shows the editor.</summary>
    private readonly Window _window;

    /// <summary>Initializes a new instance of the <see cref="EditorWindow"/> class.</summary>
    /// <param name="answer">Creates the outcomes of a script.</param>
    /// <param name="panes">Views offered beside the grid.</param>
    private EditorWindow(Func<string, IEnumerable<StatementResult>> answer, IReadOnlyList<ResultPane> panes)
    {
        Session = new(answer);
        Editor = QueryView.Create(Session, _settings, _work, new(static () => { }, static _ => { }, (name, text) => Inspected = (name, text)) { Panes = panes, Prepare = PrepareAsync });
        _window = new() { Width = WindowWidth, Height = WindowHeight, Content = Editor };
        _window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Gets the source.</summary>
    internal ScriptSession Session { get; }

    /// <summary>Gets the editor.</summary>
    internal QueryView Editor { get; }

    /// <summary>Gets the preferences.</summary>
    internal Settings Settings => _settings.State.Value;

    /// <summary>Gets the latest short outcome.</summary>
    internal string Latest => _work.Latest.Value.Text;

    /// <summary>Gets or sets the task that ends before a script starts, or null for a script that starts at once.</summary>
    internal Task? Preparing { get; set; }

    /// <summary>Gets the latest value shown in full.</summary>
    internal (string Name, string Text) Inspected { get; private set; }

    /// <summary>Gets the entries of the strip of results, or an empty text when it is hidden.</summary>
    internal string Results => Titles(nameof(Results));

    /// <summary>Gets the entries of the switch between the grid and other views, or an empty text when it is hidden.</summary>
    internal string Panes => Titles("Views of the result");

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Editor.DisposeAsync();
        await Session.DisposeAsync();
        _window.Close();
        _work.Dispose();
        _settings.Dispose();
    }

    /// <summary>Runs a check on the interface thread.</summary>
    /// <param name="answer">Creates the outcomes of a script.</param>
    /// <param name="check">Interface check.</param>
    /// <param name="panes">Views offered beside the grid.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(Func<string, IEnumerable<StatementResult>> answer, Func<EditorWindow, Task> check, params ResultPane[] panes) =>
        Interface.RunAsync(async (_, _) =>
        {
            await using var window = new EditorWindow(answer, panes);
            await check(window);
        });

    /// <summary>Runs a script and waits until its outcome is displayed.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Completion of the script.</returns>
    internal async Task ExecuteAsync(string sql)
    {
        Editor.Sql = sql;
        Press("Run");
        await FinishedAsync();
    }

    /// <summary>Waits until no script runs.</summary>
    /// <returns>Completion of the present script.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task FinishedAsync() => Interface.UntilAsync(() => Interface.Find<Button>(Editor, static button => button.Content is "Run").IsEnabled);

    /// <summary>Presses a button.</summary>
    /// <param name="name">Text of the button.</param>
    internal void Press(string name)
    {
        Interface.Find<Button>(Editor, button => button.Content as string == name && button.IsEffectivelyVisible).RaiseEvent(new(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Selects an entry of a strip.</summary>
    /// <param name="title">Text of the entry.</param>
    internal void Choose(string title)
    {
        Interface.Find<TabStripItem>(Editor, item => item.Content as string == title).IsSelected = true;
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Reports whether a text is visible.</summary>
    /// <param name="start">Start of the text.</param>
    /// <returns>Whether a label shows it.</returns>
    internal bool Shows(string start)
    {
        Dispatcher.UIThread.RunJobs();
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Editor))
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { } text } && text.StartsWith(start, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Allows a script when a check wants it to start.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="script">Script.</param>
    /// <returns>The same script.</returns>
    private async Task<QueryScript?> PrepareAsync(QueryView editor, QueryScript script)
    {
        await (Preparing ?? Task.CompletedTask);
        return script;
    }

    /// <summary>Lists the entries of a strip.</summary>
    /// <param name="name">Accessible name.</param>
    /// <returns>Entries separated by semicolons.</returns>
    private string Titles(string name)
    {
        Dispatcher.UIThread.RunJobs();
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Editor))
        {
            if (visual is TabStrip { IsEffectivelyVisible: true } strip && AutomationProperties.GetName(strip) == name)
            {
                return string.Join(';', Array.ConvertAll([.. strip.Items], static item => ((TabStripItem)item!).Content));
            }
        }

        return string.Empty;
    }
}
