// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks what happens before, while and after an editor runs a script.</summary>
public sealed class QueryRunTests
{
    /// <summary>Accessible name of the input for a schema.</summary>
    private const string SchemaInput = "Schema";

    /// <summary>Script that fills a table on every source.</summary>
    private const string Items = "CREATE TABLE items(id INTEGER, name VARCHAR(20)); INSERT INTO items VALUES (1, 'a'), (2, 'b'), (3, 'c');";

    /// <summary>Counts the prepared rows.</summary>
    private const string Count = "SELECT count(*) FROM items";

    /// <summary>Text after a question was refused.</summary>
    private const string NotStarted = "Not started";

    /// <summary>Tables of which two have the same name.</summary>
    private const string Things = "CREATE SCHEMA other; CREATE TABLE other.things (id INTEGER); CREATE TABLE things (id INTEGER); CREATE TABLE lists (id INTEGER)";

    /// <summary>Lists every kind of source with SQL.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => QueryWindow.Sources();

    /// <summary>Parameters are asked once, are sent with their type and return the next time.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ParametersAreAskedAndRemembered(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        var mark = window.Page.Session.Adapter is "ReactiveDB" ? "$" : ":";
        mark = window.Page.Session.Adapter is Servers.MySql ? "@" : mark;
        window.Press($"SELECT name FROM items WHERE id = {mark}id AND name <> {mark}other AND {mark}id > 0", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Input<TextBox>(window, $"Value of {mark}id").Text = "2";
        Input<TextBox>(window, $"Value of {mark}other").Text = "x";
        await window.AnswerAsync("Run");
        await Assert.That(await window.FinishAsync()).IsEqualTo("b");

        Interface.Press(window.View, PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        await Assert.That(Input<TextBox>(window, $"Value of {mark}id").Text).IsEqualTo("2");
        Interface.Press(window.View, PhysicalKey.Escape);
        await Interface.UntilAsync(() => window.Shows(NotStarted));
    });

    /// <summary>The form of a parameter that had no value the last time takes the keyboard too, so that no key goes to the script behind it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingValueTakesTheKeyboard() => QueryWindow.RunAsync(Items, static async window =>
    {
        const string type = "Type of $id";
        window.Press("SELECT $id", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Input<ComboBox>(window, type).SelectedIndex = (int)UI.State.Code.ParameterType.Null;
        await window.AnswerAsync("Run");
        _ = await window.FinishAsync();
        Interface.Press(window.View, PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        await Assert.That(Interface.Focused(window.View)).IsSameReferenceAs(Input<ComboBox>(window, type));
    });

    /// <summary>The explorer shows the number of rows after a script added or deleted some.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplorerCountsRows() => QueryWindow.RunAsync(Items, static async window =>
    {
        const int Added = 5;
        await window.Shell.RefreshAsync(window.Page.Session);
        _ = await window.ExecuteAsync("INSERT INTO items VALUES (4, 'd'), (5, 'e')");
        await Interface.UntilAsync(() => Count() == Added);
        _ = await window.ExecuteAsync("DELETE FROM items WHERE id > 0");
        await Interface.UntilAsync(() => Count() == 0);

        long? Count() => window.Shell.Explorer.FindTable(window.Page.Session, "items")?.Rows;
    });

    /// <summary>Question marks receive values in their order, also over several statements, and a mistake stays at its place.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuestionMarksWork(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        window.Press("UPDATE items SET name = ? WHERE id = ?; SELECT name FROM items WHERE id = 3", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Input<TextBox>(window, "Value of Parameter 1").Text = "7";
        Input<ComboBox>(window, "Type of Parameter 1").SelectedIndex = (int)UI.State.Code.ParameterType.Text;
        Input<TextBox>(window, "Value of Parameter 2").Text = "3";
        await window.AnswerAsync("Run");
        _ = await window.FinishAsync();
        await Assert.That(window.Query.Current!.Failure).IsNull();
        await Assert.That(await window.ExecuteAsync("SELECT name FROM items WHERE id = 3")).IsEqualTo("7");
    });

    /// <summary>Parameters work in every part of a query and also where a query is stored.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ParametersWorkInJoins(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        window.Press(
            """
            INSERT INTO items SELECT 9, max(a.name) FROM items a JOIN items b ON b.id = a.id WHERE b.id > :low;
            SELECT a.name, count(*) AS uses FROM items a JOIN items b ON b.id = a.id WHERE b.id > :low AND b.id < 9 GROUP BY a.name HAVING count(*) < :high
            """,
            PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Input<TextBox>(window, "Value of :low").Text = "2";
        Input<TextBox>(window, "Value of :high").Text = "5";
        await window.AnswerAsync("Run");
        await Assert.That(await window.FinishAsync()).IsEqualTo("c");
        await Assert.That(await window.ExecuteAsync("SELECT name FROM items WHERE id = 9")).IsEqualTo("c");
    });

    /// <summary>A value of the wrong type is explained in the form.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WrongValuesAreExplained() => QueryWindow.RunAsync(Items, static async window =>
    {
        window.Press("SELECT $day", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Input<TextBox>(window, "Value of $day").Text = "tomorrow";
        Input<ComboBox>(window, "Type of $day").SelectedIndex = (int)UI.State.Code.ParameterType.Date;
        Interface.Click(window.Shell.Dialogs, "Run");
        await Interface.UntilAsync(() => window.Shows("'tomorrow' is not a date"));
        await Assert.That(window.Shell.Dialogs.IsOpen).IsTrue();
        await Assert.That(window.Query.Current).IsNull();
    });

    /// <summary>A statement that removes everything names its target and the rows, and runs only after an answer.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DangerousStatementsAsk(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        window.Press("DELETE FROM items", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        await Assert.That(window.Shows("Delete every row of items?")).IsTrue();
        if (window.Page.Session is NativeSession)
        {
            await Assert.That(window.Shows("items has 3 rows.")).IsTrue();
        }

        Interface.Press(window.View, PhysicalKey.Escape);
        await Interface.UntilAsync(() => window.Shows(NotStarted));
        await Assert.That(window.Query.Current).IsNull();

        Interface.Press(window.View, PhysicalKey.F5);
        await window.AnswerAsync("Delete");
        _ = await window.FinishAsync();
        await Assert.That(Text(await window.ExecuteAsync(Count))).IsEqualTo("0");
    });

    /// <summary>Tables with the same name in two schemas can be told apart before they are removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SimilarTargetsShowTheirSchema() => QueryWindow.RunAsync(Things, static async window =>
    {
        window.Press("DROP TABLE other.things; DROP TABLE main.things; DROP TABLE lists", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        await Assert.That(window.Shows("Drop table other.things")).IsTrue();
        await Assert.That(window.Shows("Drop table main.things")).IsTrue();
        await Assert.That(window.Shows("Drop table lists")).IsTrue();
        Interface.Press(window.View, PhysicalKey.Escape);
        await Interface.UntilAsync(() => window.Shows(NotStarted));
    });

    /// <summary>A user who turned the questions off is not asked.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuestionsCanBeTurnedOff() => QueryWindow.RunAsync(Items, static async window =>
    {
        window.Shell.Settings.Update(static settings => settings with { ConfirmDestructive = false });
        _ = await window.ExecuteAsync("DROP TABLE items");
        await Assert.That(window.Query.Current!.Phase.Value).IsEqualTo(RunPhase.Completed);
    });

    /// <summary>An open transaction offers its two ends, and closing the editor asks.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TransactionsCanBeEnded(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        _ = await window.ExecuteAsync("BEGIN; DELETE FROM items WHERE id = 1");
        await Interface.UntilAsync(() => window.Shows("transaction"));
        var closing = window.Page.CanCloseAsync().AsTask();
        await window.AnswerAsync("Cancel");
        await Assert.That(await closing).IsFalse();
        Interface.Click(window.Query, "Roll back");
        await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
        await Assert.That(Text(await window.ExecuteAsync(Count))).IsEqualTo("3");

        _ = await window.ExecuteAsync("BEGIN; DELETE FROM items WHERE id = 1");
        Interface.Click(window.Query, "Commit");
        await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
        await Assert.That(Text(await window.ExecuteAsync(Count))).IsEqualTo("2");
    });

    /// <summary>Changes of named tables can be undone after the script ended, also those of a transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangesAreRecorded() => QueryWindow.RunAsync("CREATE TABLE items(id INTEGER PRIMARY KEY, name TEXT); INSERT INTO items VALUES (1, 'a')", static async window =>
    {
        var undo = ((NativeSession)window.Page.Session).Undo;
        _ = await window.ExecuteAsync("UPDATE items SET name = 'z' WHERE id = 1");
        await Assert.That(undo.Entries.Value.Count).IsNotEqualTo(0);
        _ = await undo.UndoAsync(undo.Entries.Value[0], CancellationToken.None);
        await Assert.That(await window.ExecuteAsync("SELECT name FROM items WHERE id = 1")).IsEqualTo("a");

        _ = await window.ExecuteAsync("BEGIN; UPDATE items SET name = 'y' WHERE id = 1");
        Interface.Click(window.Query, "Commit");
        await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
        await Assert.That(undo.Entries.Value.Count).IsNotEqualTo(0);
        _ = await undo.UndoAsync(undo.Entries.Value[0], CancellationToken.None);
        await Assert.That(await window.ExecuteAsync("SELECT name FROM items WHERE id = 1")).IsEqualTo("a");
    });

    /// <summary>A script that fails inside its own transaction says that nothing was changed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedTransactionIsUndone() => QueryWindow.RunAsync("CREATE TABLE items(id INTEGER)", static async window =>
    {
        _ = await window.ExecuteAsync("BEGIN; INSERT INTO items VALUES (1); SELECT missing FROM items");
        await Assert.That(window.Shows("The changes of its transaction were undone.")).IsTrue();
        await Assert.That(window.Shows("Done in ")).IsTrue();
        await Assert.That(window.Query.InTransaction).IsFalse();
        await Assert.That(Text(await window.ExecuteAsync(Count))).IsEqualTo("0");
    });

    /// <summary>An editor knows the schema of a new connection, so that proposals leave it out.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task DefaultSchemaIsKnown(string source)
    {
        await using var scope = await Servers.TryOpenAsync(source);
        if (scope is null)
        {
            return;
        }

        await QueryWindow.RunAsync(source, Items, static async window =>
        {
            await Interface.UntilAsync(() => window.Query.Schema is not null);
            window.Press("SELECT * FROM ite|", PhysicalKey.Space, RawInputModifiers.Control);
            await Interface.UntilAsync(() => window.Query.Assistant.Proposals.IsOpen);
            Interface.Press(window.View, PhysicalKey.Enter);
            await Assert.That(window.Page.Sql).IsEqualTo("SELECT * FROM items");
        });
    }

    /// <summary>The choice of schemas appears when a script creates the second one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewSchemaIsOffered() => QueryWindow.RunAsync(Items, static async window =>
    {
        var input = Input<ComboBox>(window, SchemaInput);
        _ = await window.ExecuteAsync("SELECT 1 AS one");
        await Assert.That(input.IsVisible).IsFalse();
        _ = await window.ExecuteAsync("CREATE SCHEMA other; BEGIN");
        await Interface.UntilAsync(() => input is { IsVisible: true, SelectedItem: "main" });
        Interface.Click(window.Query, "Roll back");
        await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
    });

    /// <summary>The schema of an editor can be selected and follows the script.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SchemaCanBeSelected() => QueryWindow.RunAsync("CREATE SCHEMA other; CREATE TABLE other.things AS SELECT 'five' AS id; CREATE TABLE things AS SELECT 'six' AS id", static async window =>
    {
        var input = Input<ComboBox>(window, SchemaInput);
        await Interface.UntilAsync(() => input.IsVisible && input.SelectedIndex >= 0);
        input.SelectedItem = "other";
        await Interface.UntilAsync(() => window.Query.Schema == "other");
        await Assert.That(await window.ExecuteAsync("SELECT id FROM things")).IsEqualTo("five");
        _ = await window.ExecuteAsync("USE main");
        await Interface.UntilAsync(() => input.SelectedItem is "main");
        await Assert.That(await window.ExecuteAsync("SELECT id FROM things")).IsEqualTo("six");
    });

    /// <summary>An editor over a server selects its schema for its own connection.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task ServerSchemaCanBeSelected(string source)
    {
        await using var scope = await Servers.TryOpenAsync(source);
        if (scope is null)
        {
            return;
        }

        await QueryWindow.RunAsync(source, Items, static async window =>
        {
            if (window.Page.Session.Adapter is Servers.SqlServer)
            {
                // The schema belongs to the account there, so that nothing can be selected.
                await Interface.UntilAsync(() => window.Query.Schema is "dbo");
                await Assert.That(() => Input<ComboBox>(window, SchemaInput)).Throws<InvalidOperationException>();
                return;
            }

            var input = Input<ComboBox>(window, SchemaInput);
            await Interface.UntilAsync(() => input.IsVisible);
            await Interface.UntilAsync(() => input.IsEnabled && input.ItemCount > 1);
            input.SelectedItem = "information_schema";
            if (input.SelectedIndex >= 0)
            {
                await Interface.UntilAsync(() => window.Query.Schema == "information_schema");
            }

            await Assert.That(window.Query.Current).IsNull();
        });
    }

    /// <summary>Converts a number to text, because sources count with different types.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string? Text(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Finds an input by its accessible name.</summary>
    /// <typeparam name="T">Type of the input.</typeparam>
    /// <param name="window">Application.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>The input.</returns>
    /// <exception cref="InvalidOperationException">There is no such input.</exception>
    private static T Input<T>(QueryWindow window, string name)
        where T : Control
    {
        foreach (var visual in ((Visual)(window.Shell.Dialogs.IsOpen ? window.Shell.Dialogs : window.Query)).GetVisualDescendants())
        {
            if (visual is T input && AutomationProperties.GetName(input) == name)
            {
                return input;
            }
        }

        throw new InvalidOperationException($"There is no {name}.");
    }
}
