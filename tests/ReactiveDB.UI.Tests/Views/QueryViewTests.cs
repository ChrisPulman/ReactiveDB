// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks editors and the presentation of their results.</summary>
public sealed class QueryViewTests
{
    /// <summary>Script with several outcomes.</summary>
    private const string Several = "several";

    /// <summary>Script with one result.</summary>
    private const string Single = "single";

    /// <summary>Script with a result without rows.</summary>
    private const string Empty = "empty";

    /// <summary>Script that never returns a row.</summary>
    private const string Waiting = "waiting";

    /// <summary>Script with one command.</summary>
    private const string Command = "command";

    /// <summary>Script that reads rows and therefore can be repeated.</summary>
    private const string Read = "SELECT price FROM items";

    /// <summary>Title of another view of the rows.</summary>
    private const string Other = "Other";

    /// <summary>Column names of the prepared rows.</summary>
    private const string Columns = "id,name";

    /// <summary>Position of the second row limit, which is not the default.</summary>
    private const int SecondLimit = 1;

    /// <summary>Rows fetched with the second limit, including the one that shows whether there are more.</summary>
    private const int SecondLimitRows = 10_001;

    /// <summary>A script with several outcomes shows a strip, and a single outcome shows only itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsStripForSeveralOutcomes() => EditorWindow.RunAsync(Answer, static async window =>
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        await window.ExecuteAsync(Several);
        await Assert.That(window.Results).IsEqualTo("Result 1 (3);Result 2 (0);Messages");
        await Assert.That(window.Editor.Results.Grid.Source!.Count).IsEqualTo(1 + 1 + 1);
        window.Choose("Result 2 (0)");
        await Assert.That(window.Editor.Results.Grid.Columns.Count).IsEqualTo(1 + 1);
        await Assert.That(window.Shows("No rows were found.")).IsTrue();
        window.Choose("Messages");
        await Assert.That(window.Shows("1. INSERT INTO t VALUES (1)")).IsTrue();
        await window.ExecuteAsync(Single);
        await Assert.That(window.Results).IsEmpty();
        await Assert.That(window.Shows("1 row in ")).IsTrue();
        await window.ExecuteAsync(Command);
        await Assert.That(window.Shows("1 row changed in ")).IsTrue();
        await Assert.That(window.Editor.Results.Grid.Source).IsNull();
        await window.ExecuteAsync(Empty);
        await Assert.That(window.Editor.Results.Grid.Columns.Count).IsEqualTo(1 + 1);
    });

    /// <summary>A canceled query without rows does not claim that there are none.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsCanceledQueries() => EditorWindow.RunAsync(Answer, static async window =>
    {
        window.Editor.Sql = Waiting;
        window.Press("Run");
        await Interface.UntilAsync(() => window.Editor.Current is { Outcomes.Count: 1 } && window.Shows("Running"));
        window.Press("Cancel");
        await window.FinishedAsync();
        await Interface.UntilAsync(() => window.Shows("Canceled after"));
        await Assert.That(window.Shows("The query was canceled before it returned a row.")).IsTrue();
        await window.ExecuteAsync(Empty);
        await Assert.That(window.Shows("No rows were found.")).IsTrue();
    });

    /// <summary>A failure offers the nearest name and marks the mistake, and the results before it stay available.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsFailures() => EditorWindow.RunAsync(Answer, static async window =>
    {
        window.Session.Tables.Add("prices");
        window.Session.Channels[0].Failure = new ArgumentException("Unknown mapped column 'price'.");
        await window.ExecuteAsync(Read);
        await Interface.UntilAsync(() => window.Shows("Did you mean prices?"));
        await Assert.That(window.Shows("There is no column named 'price'.")).IsTrue();
        await Assert.That(window.Results).IsEqualTo("Result 1 (1);Messages");
        await Assert.That(window.Shows($"1. {Read}")).IsTrue();
        window.Press("Show in editor");
        var editor = window.Editor.Editor;
        await Assert.That(editor.Buffer.Selected).IsEqualTo("price");
        await Assert.That(editor.IsFocused).IsTrue();
        window.Choose("Result 1 (1)");
        await Assert.That(window.Editor.Results.Grid.IsEffectivelyVisible).IsTrue();
        window.Session.Channels[0].Failure = null;
        await window.ExecuteAsync(Read);
        await Assert.That(window.Editor.Results.Grid.IsEffectivelyVisible).IsTrue();
        await Assert.That(window.Results).IsEmpty();
    });

    /// <summary>A row limit belongs to its editor, and the editor closes its channel.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsLimitAndChannelForEachEditor()
    {
        ScriptChannel? channel = null;
        await EditorWindow.RunAsync(Answer, async window =>
        {
            var limit = Interface.Find<ComboBox>(window.Editor);
            limit.SelectedIndex = SecondLimit;
            await window.ExecuteAsync(Single);
            await window.ExecuteAsync(Single);
            channel = window.Session.Channels[0];
            await Assert.That(window.Session.Channels.Count).IsEqualTo(1);
            await Assert.That(channel.Limits[^1]).IsEqualTo(SecondLimitRows);
            await Assert.That(window.Settings.RowLimit).IsEqualTo(Settings.DefaultRowLimit);
        });
        await Assert.That(channel!.IsClosed).IsTrue();
    }

    /// <summary>A live editor repeats its query after changes with a limited number of rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RepeatsLiveQueries() => EditorWindow.RunAsync(Answer, static async window =>
    {
        var limit = Interface.Find<ComboBox>(window.Editor);
        limit.SelectedIndex = limit.ItemCount - 1;
        await window.ExecuteAsync(Read);
        var channel = window.Session.Channels[0];
        await Assert.That(channel.Limits[^1]).IsEqualTo(0);
        Interface.Find<ToggleSwitch>(window.Editor).IsChecked = true;
        var before = window.Editor.Results.Grid.Source;
        window.Session.Change();
        await Interface.UntilAsync(() => channel.Limits.Count > 1);
        await window.FinishedAsync();
        await Interface.UntilAsync(() => !ReferenceEquals(before, window.Editor.Results.Grid.Source));
        await Assert.That(channel.Limits[^1]).IsEqualTo(QueryView.MaximumLiveRows + 1);
        await Assert.That(before!.Row(0)).IsNull();
        await Assert.That(window.Editor.Results.Grid.Source!.Row(0)).IsNotNull();
    });

    /// <summary>The keyboard stays in another view of the rows when the query runs again and the view is created again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherViewKeepsTheKeyboard() => EditorWindow.RunAsync(
        Answer,
        static async window =>
        {
            const string second = "Second";
            await window.ExecuteAsync(Read);
            window.Choose(Other);
            await Assert.That(Interface.Find<Button>(window.Editor, static button => button.Content is second).Focus()).IsTrue();
            Interface.Find<ToggleSwitch>(window.Editor).IsChecked = true;
            var before = window.Editor.Results.Grid.Source;
            window.Session.Change();
            await Interface.UntilAsync(() => !ReferenceEquals(before, window.Editor.Results.Grid.Source) && !window.Editor.Bar.IsRunning);
            await Assert.That((Interface.Focused(window.Editor) as Button)?.Content).IsEqualTo(second);
        },
        new ResultPane(Other, static context => context.Rows.Count != 0, static _ => new StackPanel { Children = { new Button { Content = "First" }, new Button { Content = "Second" } } }));

    /// <summary>Other views are offered for finished results they apply to, and released when the result changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OffersOtherViews()
    {
        var created = new List<OtherView>();
        await EditorWindow.RunAsync(
            Answer,
            async window =>
            {
                await window.ExecuteAsync(Empty);
                await Assert.That(window.Panes).IsEmpty();
                await window.ExecuteAsync(Single);
                await Assert.That(window.Panes).IsEqualTo("Grid;Other");
                window.Choose(Other);
                await Assert.That(created[0].IsEffectivelyVisible).IsTrue();
                await Assert.That(window.Editor.Results.Grid.IsEffectivelyVisible).IsFalse();
                await Assert.That(window.Editor.Results.Panel.Summary.IsVisible).IsFalse();
                window.Choose("Grid");
                await Assert.That(window.Editor.Results.Panel.Summary.IsVisible).IsTrue();
                await window.ExecuteAsync(Command);
                await Assert.That(created[0].IsDisposed).IsTrue();
                await Assert.That(created.Count).IsEqualTo(1);
            },
            new ResultPane(Other, static context => context.Rows.Count != 0 && context.Columns.Current.Length == 1 + 1, Create));

        OtherView Create(ResultContext context)
        {
            var view = new OtherView { Tag = context };
            created.Add(view);
            return view;
        }
    }

    /// <summary>A very long value is cut before it reaches a text control.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LimitsShownValue() => EditorWindow.RunAsync(
        static sql => [new(sql, SessionReader.Rows(Columns, [[new string('x', QueryView.MaximumValueLength + 1), null]]), 0)],
        static async window =>
        {
            await window.ExecuteAsync(Single);
            window.Editor.Results.Grid.Opened.OnNext(("id", window.Editor.Results.Grid.Source!.Row(0)![0]));
            await Interface.UntilAsync(() => window.Inspected.Name == "id");
            await Assert.That(window.Inspected.Text).Contains("first 100,000 characters");
        });

    /// <summary>Creates the outcomes of a script.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Outcomes.</returns>
    private static IEnumerable<StatementResult> Answer(string sql) => sql switch
    {
        Several =>
        [
            new("INSERT INTO t VALUES (1)", null, 1),
            new("SELECT 1", SessionReader.Rows(Columns, "1|a;2|b;3|c"), 0),
            new("SELECT 2", SessionReader.Rows(Columns, []), 0),
        ],
        Command => [new(sql, null, 1)],
        Empty => [new(sql, SessionReader.Rows(Columns, []), 0)],
        Waiting => [new(sql, new(new(), WaitAsync()), 0)],
        _ => [new(sql, SessionReader.Rows(Columns, "1|a"), 0)],
    };

    /// <summary>Waits for a row that never comes.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>No rows.</returns>
    private static async IAsyncEnumerable<object?[]> WaitAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        yield break;
    }
}
