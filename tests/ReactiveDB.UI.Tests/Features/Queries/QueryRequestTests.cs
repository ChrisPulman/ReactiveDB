// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks that keys, buttons and choices count that arrive while an editor is still busy.</summary>
public sealed class QueryRequestTests
{
    /// <summary>Script that fills two schemas.</summary>
    private const string Schemas = "CREATE SCHEMA other; CREATE TABLE other.things AS SELECT 'five' AS id; CREATE TABLE things AS SELECT 'six' AS id";

    /// <summary>Schema that is not selected at first.</summary>
    private const string Other = "other";

    /// <summary>Reads the table with the same name in the selected schema.</summary>
    private const string Things = "SELECT id FROM things";

    /// <summary>Query that runs until it is canceled.</summary>
    private const string Endless = "SELECT sum(a.range * b.range) FROM range(1000000) a, range(1000000) b";

    /// <summary>Query that is repeated after changes.</summary>
    private const string First = "SELECT price FROM items";

    /// <summary>Query that the user runs during a repetition.</summary>
    private const string Second = "SELECT name FROM items";

    /// <summary>Script that changes rows.</summary>
    private const string Change = "UPDATE items SET name = 'b' WHERE id = 1";

    /// <summary>Script that needs permission.</summary>
    private const string Dangerous = "DELETE FROM items";

    /// <summary>Button that keeps everything as it is.</summary>
    private const string Cancel = "Cancel";

    /// <summary>Longest wait for a script.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Lists the ways to stop a script before it starts.</summary>
    /// <returns>Whether the button is used instead of the key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<bool> Ways() => [false, true];

    /// <summary>An editor whose script still changes rows asks before it closes, although its text is saved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosingAsksWhileAScriptChangesRows()
    {
        var answers = new HeldAnswers();
        await QueryWindow.RunAsync(new ScriptSession(answers.Answer), async window =>
        {
            answers.Hold();
            window.Press(Change, PhysicalKey.F5);
            window.Page.MarkSaved(window.Page.Version);
            await Interface.UntilAsync(() => window.Query.Bar.IsRunning);
            var run = window.Query.Current!;
            var closing = window.Shell.Pages.CloseAsync(window.Page);
            await window.AnswerAsync(Cancel);
            await Assert.That(await closing).IsFalse();
            answers.Release();
            await Assert.That(await window.FinishAsync()).IsEqualTo(Change);
            await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Completed);

            answers.Hold();
            window.Press(Change, PhysicalKey.F5);
            window.Page.MarkSaved(window.Page.Version);
            await Interface.UntilAsync(() => window.Query.Bar.IsRunning);
            closing = window.Shell.Pages.CloseAsync(window.Page);
            await window.AnswerAsync("Stop and close");
            await Assert.That(await closing).IsTrue();
        });
    }

    /// <summary>F5 runs the new text at once while the earlier query is repeated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScriptReplacesARepetition()
    {
        var answers = new HeldAnswers();
        var session = new ScriptSession(answers.Answer);
        await QueryWindow.RunAsync(session, async window =>
        {
            await RepeatAsync(window, session, answers);
            await Assert.That(Interface.Find<Button>(window.Query, static button => button.Content is "Run").IsEffectivelyEnabled).IsTrue();
            answers.Release(Second);
            window.Press(Second, PhysicalKey.F5);
            await Interface.UntilAsync(() => window.Query.Current?.Sql == Second);
            await Assert.That(await window.FinishAsync()).IsEqualTo(Second);
            await Assert.That(window.Query.IsRepeating).IsFalse();
            await Assert.That(window.Query.Results.Grid.Source!.Row(0)![0]).IsEqualTo(Second);
        });
    }

    /// <summary>A repetition goes on when the user does not permit another script.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusedScriptKeepsTheRepetition()
    {
        var answers = new HeldAnswers();
        var session = new ScriptSession(answers.Answer);
        await QueryWindow.RunAsync(session, async window =>
        {
            await RepeatAsync(window, session, answers);
            var repetition = window.Query.Current!;
            window.Press(Dangerous, PhysicalKey.F5);
            await window.AnswerAsync(Cancel);
            await Assert.That(repetition.IsCanceling).IsFalse();
            answers.Release();
            await window.FinishAsync();
            await Assert.That(window.Query.Current).IsSameReferenceAs(repetition);
            await Assert.That(window.Query.Results.Grid.Source!.Row(0)![0]).IsEqualTo(First);
        });
    }

    /// <summary>F5 counts right after the end of a script, before its outcome is visible, and that outcome is still reported.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScriptStartsRightAfterAnother()
    {
        var answers = new HeldAnswers();
        await QueryWindow.RunAsync(new ScriptSession(answers.Answer), async window =>
        {
            var finished = new List<string>();
            using var outcomes = window.Query.Finished.Subscribe(run => finished.Add(run.Sql));
            answers.Hold();
            window.Press(First, PhysicalKey.F5);
            await Interface.UntilAsync(() => window.Query.Bar.IsRunning);
            var run = window.Query.Current!;

            // The outcome needs the interface thread, which stays here until the key has come.
            answers.Release();
            _ = SpinWait.SpinUntil(() => run.Completion.IsCompleted, Limit);
            window.Page.Sql = Second;
            await Assert.That(window.Page.HandleKey(Key.F5, KeyModifiers.None)).IsTrue();
            await Interface.UntilAsync(() => window.IsFinished && window.Query.Current?.Sql == Second);
            await Assert.That(string.Join(" / ", finished)).IsEqualTo($"{First} / {Second}");
        });
    }

    /// <summary>A script that is stopped while its rows are counted asks nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoppedScriptAsksNothing()
    {
        // The number of rows needs the list of tables, which waits until both keys were pressed.
        var tables = new TaskCompletionSource<IReadOnlyList<TableModel>>(TaskCreationOptions.RunContinuationsAsynchronously);
        await QueryWindow.RunAsync(new CatalogSession(() => tables.Task), async window =>
        {
            window.Page.Sql = Dangerous;
            _ = window.Page.HandleKey(Key.F5, KeyModifiers.None);
            _ = window.Page.HandleKey(Key.Escape, KeyModifiers.None);
            tables.SetResult([]);
            await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen || window.Shows("Not started"));
            await Assert.That(window.Shell.Dialogs.IsOpen).IsFalse();
            await Assert.That(window.Query.Current).IsNull();
        });
    }

    /// <summary>The question about a script takes the keyboard when the user has pressed the key of the script again while it was prepared, and not after another key.</summary>
    /// <param name="key">Second key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(PhysicalKey.F5)]
    [Arguments(PhysicalKey.ArrowRight)]
    public async Task SecondRunWaitsForTheQuestion(PhysicalKey key)
    {
        var tables = new TaskCompletionSource<IReadOnlyList<TableModel>>(TaskCreationOptions.RunContinuationsAsynchronously);
        await QueryWindow.RunAsync(new CatalogSession(() => tables.Task), async window =>
        {
            window.Press(Dangerous, PhysicalKey.F5);
            Interface.Press(window.Query, key);
            tables.SetResult([]);
            await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
            Dispatcher.UIThread.RunJobs();
            await Assert.That(Interface.Focused(window.Query) is Button).IsEqualTo(key is PhysicalKey.F5);
            Interface.Press(window.Query, PhysicalKey.Escape);
            Interface.Press(window.Query, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
        });
    }

    /// <summary>A button of the open transaction tells why it does nothing while a script waits for other work.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommitTellsThatAScriptWaits() => QueryWindow.RunAsync("CREATE TABLE items(id INTEGER)", static async window =>
    {
        const string rows = "SELECT count(*) FROM items";
        _ = await window.ExecuteAsync("BEGIN; INSERT INTO items VALUES (1)");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = window.Query.UseAsync(async (_, token) =>
        {
            await release.Task.WaitAsync(token);
            return 0;
        });
        window.Press(rows, PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shows("Waiting for other work"));
        Interface.Click(window.Query, "Commit");
        await Interface.UntilAsync(() => window.Shows("Another script is about to start."));
        release.SetResult();
        _ = await work;
        await Interface.UntilAsync(() => window.Query.Current!.Sql == rows);
        await Assert.That($"{await window.FinishAsync()}").IsEqualTo("1");
        await Assert.That(window.Query.InTransaction).IsTrue();
        _ = await window.ExecuteAsync("ROLLBACK");
    });

    /// <summary>Ctrl+Enter runs the statement at the caret of that moment, although a long text takes time to divide.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunsTheStatementOfTheKeyPress() => QueryWindow.RunAsync(new ScriptSession(new HeldAnswers().Answer), static async window =>
    {
        const int count = 100_000;
        var buffer = window.Query.Editor.Buffer;
        window.Page.Sql = $"{First};\n{string.Concat(Enumerable.Repeat("SELECT 1;\n", count))}{Second};";
        buffer.Selection = new(default);

        // The caret moves while the text is divided. A worker that is ready before only makes the check easier.
        var running = window.Query.RunStatementAsync();
        buffer.Selection = new(buffer.Text.End);
        await running;
        await Assert.That(window.Query.Current!.Sql).IsEqualTo($"{First};");
        await window.FinishAsync();
    });

    /// <summary>A script that waits for other work can be stopped before it starts, and then changes nothing.</summary>
    /// <param name="isButton">Whether the button is used instead of the key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Ways))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WaitingScriptCanBeCanceled(bool isButton) => QueryWindow.RunAsync("CREATE TABLE items(id INTEGER)", async window =>
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = window.Query.UseAsync(async (_, token) =>
        {
            await release.Task.WaitAsync(token);
            return 0;
        });
        window.Press("INSERT INTO items VALUES (1)", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shows("Waiting for other work"));
        if (isButton)
        {
            Interface.Click(window.Query, Cancel);
        }
        else
        {
            Interface.Press(window.View, PhysicalKey.Escape);
        }

        await Interface.UntilAsync(() => window.Shows("Not started"));
        await Assert.That(Interface.Focused(window.View)).IsSameReferenceAs(window.Query.Editor);
        release.SetResult();
        _ = await work;
        await Assert.That($"{await window.ExecuteAsync("SELECT count(*) FROM items")}").IsEqualTo("0");
    });

    /// <summary>A schema that is chosen while a script runs is selected after its end.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SchemaWaitsForTheScript() => QueryWindow.RunAsync(Schemas, static async window =>
    {
        var input = await ChooseAsync(window);
        await Assert.That(input.SelectedItem).IsEqualTo(Other);
        Interface.Press(window.View, PhysicalKey.Escape);
        await Interface.UntilAsync(() => window.IsFinished && window.Query.Schema == Other && !window.Query.IsBusy);
        await Assert.That(input.SelectedItem).IsEqualTo(Other);
        await Assert.That(await window.ExecuteAsync(Things)).IsEqualTo("five");
    });

    /// <summary>The list stays on the last schema when two are chosen one after another, and never shows the first one again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task LastSchemaStays()
    {
        const string later = "later";
        const string usual = "public";
        CatalogItem[] schemas = [new(CatalogKind.Schema, later), new(CatalogKind.Schema, Other), new(CatalogKind.Schema, usual)];
        var (current, reads) = (usual, 0);
        var answers = new HeldAnswers(Read);
        var catalog = new CatalogSession(static () => Task.FromResult<IReadOnlyList<TableModel>>([])) { Schemas = schemas };
        var session = new ScriptSession(answers.Answer) { Dialect = SqlDialects.PostgreSql, Catalog = catalog };
        await QueryWindow.RunAsync(session, async window =>
        {
            var input = Find(window);
            await Interface.UntilAsync(() => input.IsVisible && usual.Equals(input.SelectedItem));
            var before = Volatile.Read(ref reads);
            answers.Hold();
            answers.Release(EditorScope.Use(session, CodeLanguage.PostgreSql, schemas[1]));
            input.SelectedItem = Other;

            // The first schema is selected, and the source is asked whether it is.
            await Interface.UntilAsync(() => Volatile.Read(ref reads) > before);
            var shown = new List<object?>();
            input.SelectedItem = later;
            input.SelectionChanged += (_, _) => shown.Add(input.SelectedItem);
            answers.Release();
            await Interface.UntilAsync(() => window.Query is { Schema: later, IsBusy: false });
            await Assert.That(input.SelectedItem).IsEqualTo(later);
            await Assert.That(shown).IsEmpty();
        });

        string Read(string sql)
        {
            if (sql == EditorScope.Current(CodeLanguage.PostgreSql))
            {
                _ = Interlocked.Increment(ref reads);
                return current;
            }

            // Every choice names the usual schema too, after the chosen one.
            current = Array.Find(schemas, schema => sql.Contains(schema.Name, StringComparison.Ordinal))!.Name;
            return current;
        }
    }

    /// <summary>A chosen schema that waits for the source stays in the list when this one is read again, and does not return to the earlier one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task WaitingSchemaStaysInAnotherList()
    {
        const string usual = "public";
        List<CatalogItem> schemas = [new(CatalogKind.Schema, Other), new(CatalogKind.Schema, usual)];
        var current = usual;
        var answers = new HeldAnswers(sql => sql == EditorScope.Current(CodeLanguage.PostgreSql) ? current : current = Other);
        var catalog = new CatalogSession(static () => Task.FromResult<IReadOnlyList<TableModel>>([])) { Schemas = schemas };
        var session = new ScriptSession(answers.Answer) { Dialect = SqlDialects.PostgreSql, Catalog = catalog };
        await QueryWindow.RunAsync(session, async window =>
        {
            var input = Find(window);
            await Interface.UntilAsync(() => input.IsVisible && usual.Equals(input.SelectedItem));
            answers.Hold();
            input.SelectedItem = Other;
            await Interface.UntilAsync(() => window.Query.IsBusy);
            schemas.Add(new(CatalogKind.Schema, "added"));
            await window.Shell.RefreshAsync(session);
            await Interface.UntilAsync(() => input.ItemCount == schemas.Count);
            await Assert.That(input.SelectedItem).IsEqualTo(Other);
            answers.Release();
            await Interface.UntilAsync(() => window.Query is { Schema: Other, IsBusy: false });
            await Assert.That(input.SelectedItem).IsEqualTo(Other);
        });
    }

    /// <summary>The schemas that a script has changed wait until the open list is closed, so that the user can finish a choice in it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenListOfSchemasStays() => QueryWindow.RunAsync(Schemas, static async window =>
    {
        const int earlier = 2;
        var input = Find(window);
        await Interface.UntilAsync(() => input.IsVisible && input.SelectedIndex >= 0);
        input.IsDropDownOpen = true;
        window.View.UpdateLayout();
        await Assert.That(input.ContainerFromItem(Other)!.Focus()).IsTrue();
        var session = window.Query.Session;
        _ = await session.ExecuteAsync("CREATE SCHEMA added", CancellationToken.None);
        await window.Shell.RefreshAsync(session);

        // The list waits for the same names, and it began first.
        await Assert.That((await SourceNames.Of(session).ReadAsync()).Schemas.Count).IsGreaterThan(earlier);
        Dispatcher.UIThread.RunJobs();
        await Assert.That(input.IsDropDownOpen).IsTrue();
        await Assert.That((Interface.Focused(window.View) as ComboBoxItem)?.Content).IsEqualTo(Other);
        Interface.Press(Interface.Focused(window.View)!, PhysicalKey.Enter);
        await Interface.UntilAsync(() => window.Query is { Schema: Other, IsBusy: false } && input.ItemCount > earlier);
        await Assert.That(input.SelectedItem).IsEqualTo(Other);
    });

    /// <summary>An editor closes while a chosen schema still waits for its script.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingDoesNotWaitForTheScript() => QueryWindow.RunAsync(Schemas, static async window =>
    {
        _ = await ChooseAsync(window);
        window.Page.MarkSaved(window.Page.Version);
        var closing = window.Shell.Pages.CloseAsync(window.Page);
        await Interface.UntilAsync(() => closing.IsCompleted);
        await Assert.That(await closing).IsTrue();
    });

    /// <summary>Finds the list of schemas.</summary>
    /// <param name="window">Application.</param>
    /// <returns>The list, which can still be empty.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ComboBox Find(QueryWindow window) => Interface.Find<ComboBox>(window.Query, static input => Avalonia.Automation.AutomationProperties.GetName(input) == "Schema");

    /// <summary>Starts a query that does not end, and chooses another schema.</summary>
    /// <param name="window">Application.</param>
    /// <returns>The list of schemas.</returns>
    private static async Task<ComboBox> ChooseAsync(QueryWindow window)
    {
        var input = Find(window);
        await Interface.UntilAsync(() => input.IsVisible && input.SelectedIndex >= 0);
        window.Press(Endless, PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Query.Bar.IsRunning);
        input.SelectedItem = Other;
        await Interface.UntilAsync(() => window.Query.IsBusy);
        return input;
    }

    /// <summary>Runs a query with Live and starts a repetition that does not end.</summary>
    /// <param name="window">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="answers">Rows of the source.</param>
    /// <returns>Completion of the start.</returns>
    private static async Task RepeatAsync(QueryWindow window, ScriptSession session, HeldAnswers answers)
    {
        _ = await window.ExecuteAsync(First);
        Interface.Find<ToggleSwitch>(window.Query).IsChecked = true;
        answers.Hold();
        session.Change();
        await Interface.UntilAsync(() => window.Query is { IsRepeating: true, Bar.IsRunning: true });
    }
}
