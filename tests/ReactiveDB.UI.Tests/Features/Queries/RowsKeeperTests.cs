// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks tables and views that are created from results.</summary>
public sealed class RowsKeeperTests
{
    /// <summary>Script that fills a table.</summary>
    private const string Items = "CREATE TABLE items(id INTEGER, name VARCHAR(20)); INSERT INTO items VALUES (1, 'a'), (2, 'b'), (3, 'c');";

    /// <summary>Query over the table.</summary>
    private const string Query = "SELECT id, name FROM items WHERE id > 1;";

    /// <summary>Command that creates a table.</summary>
    private const string SaveTable = "save-as-table";

    /// <summary>Button that creates a table.</summary>
    private const string Create = "Create table";

    /// <summary>Rows of the file.</summary>
    private const int Expected = 2;

    /// <summary>Rows of the query.</summary>
    private const string Stored = "2";

    /// <summary>Lists every kind of source with SQL.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => QueryWindow.Sources();

    /// <summary>The database creates the table and the view, also when the grid shows only a part of the rows.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SourceCreatesTableAndView(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        window.Query.RowLimit = 1;
        _ = await window.ExecuteAsync(Query);
        await SaveAsync(window, SaveTable, "kept", Create);
        await SaveAsync(window, "save-as-view", "shown", "Create view");
        await Assert.That($"{await window.ExecuteAsync("SELECT count(*) FROM kept")}").IsEqualTo(Stored);
        await Assert.That($"{await window.ExecuteAsync("SELECT count(*) FROM shown")}").IsEqualTo(Stored);
    });

    /// <summary>Rows are copied when a parameter prevents the statement of the source, and a used name is explained in the form.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ParametersAreCopied(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        window.Query.RowLimit = 1;
        window.Press("SELECT id, name FROM items WHERE id > ?", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.Shell.Dialogs).Text = "1";
        await window.AnswerAsync("Run");
        _ = await window.FinishAsync();

        var saving = window.Shell.Commands.RunAsync(SaveTable);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        EnterName(window, "items");
        Interface.Click(window.Shell.Dialogs, Create);
        await Interface.UntilAsync(() => window.Shows("already exists"));
        EnterName(window, "kept");
        await window.AnswerAsync(Create);
        await saving;
        window.Shell.Pages.Activate(window.Page);
        await Assert.That($"{await window.ExecuteAsync("SELECT count(*) FROM kept")}").IsEqualTo(Stored);
        await Assert.That($"{await window.ExecuteAsync("SELECT max(name) FROM kept")}").IsEqualTo("c");
    });

    /// <summary>Copied numbers keep every decimal, and prices show no more of them than before.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DecimalsAreCopied(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        const string values = "SELECT CAST('1.123456789012345' AS DECIMAL(30, 15)) AS exact, CAST('5.5' AS DECIMAL(10, 1)) AS price FROM items WHERE id = ?";
        window.Press(values, PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.Shell.Dialogs).Text = "1";
        await window.AnswerAsync("Run");
        _ = await window.FinishAsync();
        await SaveAsync(window, SaveTable, "kept", Create);
        await Assert.That(CellText.Format(await window.ExecuteAsync("SELECT exact FROM kept"))).IsEqualTo("1.123456789012345");
        await Assert.That(CellText.Format(await window.ExecuteAsync("SELECT price FROM kept"))).IsEqualTo("5.5");
    });

    /// <summary>Rows of a repeated query can be stored although a change replaced them while the form was open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RepeatedRowsAreStored() => QueryWindow.RunAsync(Items, static async window =>
    {
        window.Press("SELECT id, name FROM items WHERE id < ?", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.Shell.Dialogs).Text = "100";
        await window.AnswerAsync("Run");
        _ = await window.FinishAsync();
        Interface.Find<ToggleSwitch>(window.Query).IsChecked = true;
        var count = window.Query.Current!.Rows!.Count;

        var saving = window.Shell.Commands.RunAsync(SaveTable);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        _ = await Task.Run(() => window.Page.Session.ExecuteAsync("INSERT INTO items VALUES (50, 'new')", CancellationToken.None).AsTask());
        await Interface.UntilAsync(() => !window.Query.Bar.IsRunning && window.Query.Current is { Phase.Value: UI.State.RunPhase.Completed, Rows: { } rows } && rows.Count > count);
        EnterName(window, "kept");
        await window.AnswerAsync(Create);
        await saving;
        window.Shell.Pages.Activate(window.Page);
        await Assert.That($"{await window.ExecuteAsync("SELECT count(*) FROM kept WHERE id = 50")}").IsEqualTo("1");
    });

    /// <summary>Rows of a file are stored in a database that is chosen in the form.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileRowsAreStored()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("prices.csv");
        await File.WriteAllTextAsync(path, "item,price\na,1.5\nb,2.5\n");
        await QueryWindow.RunAsync(string.Empty, async window =>
        {
            var file = await window.Shell.Sources.OpenPathAsync(path);
            var relation = window.Shell.Explorer.FindTable(file!, "prices.csv") ?? window.Shell.Explorer.FindTable(file!, "prices");
            window.Shell.OpenEditor!(file!, file!.SelectSql(relation!), null);
            var page = (QueryPage)window.Shell.Pages.Current!;
            page.Focus();
            Interface.Press(window.View, PhysicalKey.F5);
            await Interface.UntilAsync(() => page.Query.Current?.Rows is { Count: Expected });
            await SaveAsync(window, SaveTable, "prices", Create);
            window.Shell.Pages.Activate(window.Page);
            await Assert.That($"{await window.ExecuteAsync("SELECT CAST(sum(price) AS INTEGER) FROM prices")}").IsEqualTo("4");
        });
    }

    /// <summary>The rows before a failure are offered as a part, so that saving them runs the query again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RowsBeforeAFailureAreAPart()
    {
        var fails = false;
        await QueryWindow.RunAsync(new ScriptSession(sql => [new(sql, new(Names(), NumbersAsync(fails)), 0)]), async window =>
        {
            _ = await window.ExecuteAsync(Query);
            await Assert.That(window.Page.Offer!.IsComplete).IsTrue();
            fails = true;
            window.Press(Query, PhysicalKey.F5);
            await Interface.UntilAsync(() => window.IsFinished && window.Query.Current!.Failure is not null);

            // The failure is shown first. The user goes back to the rows.
            Interface.Find<TabStripItem>(window.Query, static item => item.Content is "Result 1 (2)").IsSelected = true;
            await Assert.That(window.Page.Offer!.Rows!.Count).IsEqualTo(Expected);
            await Assert.That(window.Page.Offer!.IsComplete).IsFalse();
        });
    }

    /// <summary>Creates the name of the only column.</summary>
    /// <returns>One name.</returns>
    private static ColumnNames Names()
    {
        var names = new ColumnNames();
        names.Set(["id"]);
        return names;
    }

    /// <summary>Returns two rows, and then ends or fails.</summary>
    /// <param name="fails">Whether the source fails.</param>
    /// <returns>Rows with one number.</returns>
    /// <exception cref="InvalidOperationException">The source fails.</exception>
    private static async IAsyncEnumerable<object?[]> NumbersAsync(bool fails)
    {
        await Task.Yield();
        for (var index = 0L; index < Expected; index++)
        {
            yield return [index];
        }

        if (fails)
        {
            throw new InvalidOperationException("Broken.");
        }
    }

    /// <summary>Enters the name of the new table or view.</summary>
    /// <param name="window">Application.</param>
    /// <param name="name">Name.</param>
    private static void EnterName(QueryWindow window, string name) =>
        Interface.Find<TextBox>(window.Shell.Dialogs, static box => AutomationProperties.GetName(box) is "Table" or "View").Text = name;

    /// <summary>Saves the rows of the active page.</summary>
    /// <param name="window">Application.</param>
    /// <param name="command">Command.</param>
    /// <param name="name">New name.</param>
    /// <param name="button">Text of the button.</param>
    /// <returns>Completion of the command.</returns>
    private static async Task SaveAsync(QueryWindow window, string command, string name, string button)
    {
        var saving = window.Shell.Commands.RunAsync(command);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        await Assert.That(LayoutCheck.Problems(window.Shell.Dialogs)).IsEmpty();
        EnterName(window, name);
        await window.AnswerAsync(button);
        await saving;
        window.Shell.Pages.Activate(window.Page);
    }
}
