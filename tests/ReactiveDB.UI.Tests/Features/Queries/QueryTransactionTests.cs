// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks what an editor says and offers after scripts that failed, and what it does between scripts.</summary>
public sealed class QueryTransactionTests
{
    /// <summary>Script that fills a table on every source.</summary>
    private const string Items = "CREATE TABLE items(id INTEGER, name VARCHAR(20)); INSERT INTO items VALUES (1, 'a')";

    /// <summary>Starts a transaction with a change.</summary>
    private const string Change = "BEGIN; UPDATE items SET name = 'b' WHERE id = 1";

    /// <summary>Counts the rows.</summary>
    private const string Count = "SELECT count(*) FROM items";

    /// <summary>Button that keeps the changes.</summary>
    private const string Commit = "Commit";

    /// <summary>Button that undoes the changes.</summary>
    private const string RollBack = "Roll back";

    /// <summary>Statement that fails.</summary>
    private const string Mistake = "INSERT INTO missing VALUES (1)";

    /// <summary>Time after which a live query would have started.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

    /// <summary>Lists every kind of source.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> All() => QueryWindow.Sources();

    /// <summary>Lists the kinds of sources with a schema for each connection.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => Without(Servers.Sqlite);

    /// <summary>Lists the kinds of sources that run the statements of a script one after the other.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Stepwise() => Without(Servers.PostgreSql);

    /// <summary>A PostgreSQL transaction that failed can only be undone, so that the changes are not lost silently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedTransactionCannotBeCommitted()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await QueryWindow.RunAsync(Servers.PostgreSql, Items, static async window =>
        {
            _ = await window.ExecuteAsync(Change);
            await Assert.That(Offers(window, Commit)).IsTrue();
            _ = await window.ExecuteAsync(Mistake);
            await Interface.UntilAsync(() => Offers(window, RollBack));
            await Assert.That(Offers(window, Commit)).IsFalse();
            await Assert.That(window.Shows("can only be undone")).IsTrue();
            await Interface.ClickWhenReadyAsync(window.Query, RollBack);
            await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);

            // Returning to a savepoint repairs the transaction.
            _ = await window.ExecuteAsync("BEGIN; UPDATE items SET name = 'c' WHERE id = 1; SAVEPOINT one");
            _ = await window.ExecuteAsync(Mistake);
            _ = await window.ExecuteAsync("ROLLBACK TO SAVEPOINT one");
            await Interface.UntilAsync(() => Offers(window, Commit));
            await Interface.ClickWhenReadyAsync(window.Query, Commit);
            await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
            await Assert.That(await window.ExecuteAsync("SELECT name FROM items")).IsEqualTo("c");
        });
    }

    /// <summary>SQL Server keeps an open transaction after most failures, and ends it itself when a value cannot be converted. The buttons follow what it does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ServerEndsTransaction()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await QueryWindow.RunAsync(Servers.SqlServer, Items, static async window =>
        {
            const string name = "SELECT name FROM items";
            _ = await window.ExecuteAsync(Change);
            _ = await window.ExecuteAsync(Mistake);
            await QuietAsync(window);
            await Assert.That(Offers(window, Commit)).IsTrue();
            var changed = await window.ExecuteAsync(name);
            _ = await window.ExecuteAsync("SELECT CONVERT(int, 'x')");
            await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
            await Assert.That(Offers(window, Commit)).IsFalse();
            await Assert.That(await window.ExecuteAsync(name)).IsNotEqualTo(changed);

            // A failed statement of a transaction that ends with every failure undoes the changes before it.
            _ = await window.ExecuteAsync($"SET XACT_ABORT ON; {Change}");
            _ = await window.ExecuteAsync("INSERT INTO items VALUES (1, 'a name that is much too long for this column')");
            await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
            await Assert.That(await window.ExecuteAsync(name)).IsNotEqualTo(changed);
        });
    }

    /// <summary>Names of tables and columns with brackets and spaces run in an editor, also after GO and in a transaction with a new table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinitionsBelongToTheTransaction()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await QueryWindow.RunAsync(Servers.SqlServer, Items, static async window =>
        {
            const string table = "[odd ]] name].[a table]";
            const string all = $"SELECT * FROM {table}";
            _ = await window.ExecuteAsync($"BEGIN TRANSACTION\nGO\nCREATE SCHEMA [odd ]] name]\nGO\nCREATE TABLE {table} ([the ]] id] int)\nGO\nINSERT INTO {table} VALUES (7)");
            await Assert.That($"{await window.ExecuteAsync(all)}").IsEqualTo("7");
            await Assert.That(Offers(window, Commit)).IsTrue();
            await Interface.ClickWhenReadyAsync(window.Query, RollBack);
            await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
            _ = await window.ExecuteAsync(all);
            await Assert.That(window.Query.Current!.Phase.Value).IsEqualTo(RunPhase.Failed);
        });
    }

    /// <summary>A failure stays visible although the editor follows the selected schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailureStaysVisible()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await QueryWindow.RunAsync(Servers.PostgreSql, Items, static async window =>
        {
            _ = await window.ExecuteAsync("BEGIN; SET search_path TO public; SELECT * FROM missing");
            await QuietAsync(window);
            await Assert.That(window.Shows("Failed after")).IsTrue();
            await Assert.That(window.Shows("An earlier statement")).IsFalse();
        });
    }

    /// <summary>A script starts although the editor is reading the selected schema.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScriptWaitsForAQuestion(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        var asking = window.Query.AskAsync("SELECT 1");
        await Assert.That(asking.IsCompleted).IsFalse();
        window.Press("SELECT 7", PhysicalKey.F5);
        await Interface.UntilAsync(() => !window.Query.Bar.IsRunning && window.Query.Current is { Phase.Value: RunPhase.Completed });
        await Assert.That($"{window.Query.Current!.Rows!.Cell(0, 0)}").IsEqualTo("7");
        _ = await asking;
    });

    /// <summary>The explorer shows a table that was created before its script failed. PostgreSQL runs the script as one unit, so that nothing remains of it there.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Stepwise))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CreatedTablesAppearAfterAFailure(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        _ = await window.ExecuteAsync("CREATE TABLE early(id INTEGER); SELECT * FROM missing");
        await Assert.That(window.Query.Current!.Phase.Value).IsEqualTo(RunPhase.Failed);
        await Interface.UntilAsync(() => window.Shell.Explorer.FindTable(window.Page.Session, "early") is not null);
    });

    /// <summary>A script with several statements also says how many rows it changed.</summary>
    /// <param name="source">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScriptsCountChangedRows(string source) => QueryWindow.RunAsync(source, Items, static async window =>
    {
        _ = await window.ExecuteAsync("INSERT INTO items VALUES (2, 'b'); INSERT INTO items VALUES (3, 'c'), (4, 'd'); SELECT count(*) FROM items");
        await Assert.That(window.Shows("3 rows changed")).IsTrue();
    });

    /// <summary>A server that saves the open transaction together with a removed table says so before it runs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenCommitIsAnnounced()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        await QueryWindow.RunAsync(Servers.MySql, Items, static async window =>
        {
            _ = await window.ExecuteAsync(Change);
            window.Press("DELETE FROM items", PhysicalKey.F5);
            await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
            await Assert.That(window.Shows("You can still undo it with Roll back")).IsTrue();
            await window.AnswerAsync("Cancel");
            window.Press("TRUNCATE TABLE items", PhysicalKey.F5);
            await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
            await Assert.That(window.Shows("saves the open transaction at once")).IsTrue();
            var earlier = window.Query.Current;
            await window.AnswerAsync("Delete");
            await Interface.UntilAsync(() => !ReferenceEquals(window.Query.Current, earlier));
            _ = await window.FinishAsync();
            await Assert.That(window.Query.InTransaction).IsFalse();
        });
    }

    /// <summary>Ending a transaction with a button is not a script that the user wrote.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ButtonsAreNotHistory() => QueryWindow.RunAsync(Items, static async window =>
    {
        _ = await window.ExecuteAsync(Change);
        await Interface.ClickWhenReadyAsync(window.Query, Commit);
        await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
        _ = window.Shell.Commands.RunAsync("query-history");
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen && window.Shows("BEGIN; UPDATE"));
        await Assert.That(window.Shows("1 script")).IsTrue();
    });

    /// <summary>The keyboard returns to the editor when the button that was pressed disappears or cannot be used any more.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ButtonsReturnTheKeyboard() => QueryWindow.RunAsync(Items, static async window =>
    {
        window.Query.Sql = Change;
        await Interface.ClickWhenReadyAsync(window.Query, "Run");
        await Interface.UntilAsync(() => window.IsFinished && window.Query.InTransaction);
        await Assert.That(Interface.Focused(window.View)).IsSameReferenceAs(window.Query.Editor);
        await Interface.ClickWhenReadyAsync(window.Query, Commit);
        await Interface.UntilAsync(() => window.IsFinished && !window.Query.InTransaction);
        await Assert.That(Interface.Focused(window.View)).IsSameReferenceAs(window.Query.Editor);
    });

    /// <summary>A repeated query waits while the rows are stored as a table, and follows the change afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LiveQueryWaitsForOtherWork() => QueryWindow.RunAsync(Items, static async window =>
    {
        const string changed = "2";
        _ = await window.ExecuteAsync(Count);
        Interface.Find<ToggleSwitch>(window.Query).IsChecked = true;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = window.Query.Current;
        var work = window.Query.UseAsync(async (_, _) =>
        {
            await release.Task;
            return 0;
        });
        _ = await Task.Run(() => window.Page.Session.ExecuteAsync("INSERT INTO items VALUES (2, 'b')", CancellationToken.None).AsTask());
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        await Interface.UntilAsync(() => System.Diagnostics.Stopwatch.GetElapsedTime(start) > Pause);
        await Assert.That(window.Query.Current).IsSameReferenceAs(before);
        release.SetResult();
        _ = await work;
        await Interface.UntilAsync(() => !window.Query.Bar.IsRunning && window.Query.Current is { Phase.Value: RunPhase.Completed, Rows: { Count: > 0 } rows } && $"{rows.Cell(0, 0)}" == changed);
    });

    /// <summary>Waits until the editor asked its source everything that follows a script.</summary>
    /// <param name="window">Application.</param>
    /// <returns>Completion of the questions.</returns>
    private static async Task QuietAsync(QueryWindow window)
    {
        await UI.State.Code.SourceNames.Of(window.Page.Session).ReadAsync();
        await Interface.UntilAsync(() => !window.Query.IsBusy);
    }

    /// <summary>Reports whether a button is offered.</summary>
    /// <param name="window">Application.</param>
    /// <param name="text">Text of the button.</param>
    /// <returns>Whether it is visible and enabled.</returns>
    private static bool Offers(QueryWindow window, string text)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.Query))
        {
            if (visual is Button { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Content: string content } && content == text)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lists the kinds of sources except for one.</summary>
    /// <param name="excluded">Adapter name.</param>
    /// <returns>Adapter names.</returns>
    private static IEnumerable<string> Without(string excluded)
    {
        foreach (var source in QueryWindow.Sources())
        {
            if (source != excluded)
            {
                yield return source;
            }
        }
    }
}
