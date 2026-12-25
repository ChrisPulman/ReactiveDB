// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks that named queries, files and the history always lead to the right editor and source.</summary>
public sealed class QueryIdentityTests
{
    /// <summary>Command that stores a query with a name.</summary>
    private const string SaveQuery = "save-query";

    /// <summary>Name of a query.</summary>
    private const string Revenue = "Revenue";

    /// <summary>First text of a query.</summary>
    private const string One = "SELECT 'one' AS text";

    /// <summary>Second text of a query.</summary>
    private const string Two = "SELECT 'two' AS text";

    /// <summary>An editor that received another name does not answer for the query that it showed before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamedQueriesKeepTheirText() => QueryWindow.RunAsync(string.Empty, static async window =>
    {
        window.Page.Sql = One;
        await SaveAsync(window, "First");
        await Assert.That(await RunAsync(window, "Run First")).IsEqualTo("one");
        await Assert.That(window.Shell.Pages.Current).IsSameReferenceAs(window.Page);

        window.Page.Sql = Two;
        await SaveAsync(window, "Second");
        await Assert.That(await RunAsync(window, "Run First")).IsEqualTo("one");
        await Assert.That(window.Shell.Pages.Current).IsNotSameReferenceAs(window.Page);
        await Assert.That(await RunAsync(window, "Run Second")).IsEqualTo("two");
        await Assert.That(window.Shell.Pages.Current).IsSameReferenceAs(window.Page);
    });

    /// <summary>A named query runs completely, although a part of its text is selected in its editor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionDoesNotShortenNamedQueries() => QueryWindow.RunAsync(string.Empty, static async window =>
    {
        const string part = "SELECT 'part' AS text";
        const string whole = "Run Whole";
        window.Page.Sql = $"{part} UNION ALL SELECT 'other' ORDER BY 1";
        await SaveAsync(window, "Whole");
        _ = await RunAsync(window, whole);
        var buffer = ((QueryPage)window.Shell.Pages.Current!).Query.Editor.Buffer;
        buffer.Selection = new(default, buffer.Text.Position(part.Length));
        await Assert.That(await RunAsync(window, whole)).IsEqualTo("other");
    });

    /// <summary>A file opens again after its editor was saved to another file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesKeepTheirText()
    {
        using var directory = new TemporaryDirectory();
        var (first, second) = (directory.File("first.sql"), directory.File("second.sql"));
        await File.WriteAllTextAsync(first, One);
        await File.WriteAllTextAsync(second, Two);
        await QueryWindow.RunAsync(string.Empty, async window =>
        {
            await window.Shell.Sources.OpenPathsAsync([first]);
            var page = (QueryPage)window.Shell.Pages.Current!;
            page.File = new(second, File.GetLastWriteTimeUtc(second));
            await window.Shell.Sources.OpenPathsAsync([first]);
            await Assert.That(window.Shell.Pages.Current).IsNotSameReferenceAs(page);
            await Assert.That(((QueryPage)window.Shell.Pages.Current!).Sql).IsEqualTo(One);
            await window.Shell.Sources.OpenPathsAsync([second]);
            await Assert.That(window.Shell.Pages.Current).IsSameReferenceAs(page);
        });
    }

    /// <summary>A named query of one database in memory runs there and not in another one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MemoryDatabasesAreToldApart() => QueryWindow.RunAsync("CREATE TABLE place AS SELECT 'here' AS name", static async window =>
    {
        const int number = 2;
        var other = await Task.Run<IDataSession>(static () => SourceFactory.CreateMemory(number));
        _ = await Task.Run(() => other.ExecuteAsync("CREATE TABLE place AS SELECT 'there' AS name", CancellationToken.None).AsTask());
        await window.Shell.Sources.AddAsync(other, null);
        window.Shell.OpenEditor!(other, "SELECT name FROM place", null);
        var page = (QueryPage)window.Shell.Pages.Current!;
        await SaveAsync(window with { Page = page }, "Place");

        await Assert.That(await RunAsync(window, "Run Place")).IsEqualTo("there");
        await Assert.That(window.Shell.Pages.Current!.Session).IsSameReferenceAs(other);
        window.Shell.Pages.Activate(window.Page);
        window.Page.Focus();
        _ = await window.ExecuteAsync("SELECT 'history'");
        await Interface.UntilAsync(() => window.Shell.Work.Items.Value.Count == 0);
        _ = window.Shell.Commands.RunAsync("query-history", new(window.Shell, other, null, page));
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen && window.Shows("2 scripts"));
        Interface.Find<CheckBox>(window.Shell.Dialogs, static box => box.Content is TextBlock { Text: { } text } && text.StartsWith("Only", StringComparison.Ordinal)).IsChecked = true;
        await Interface.UntilAsync(() => window.Shows("1 script"));
        await Assert.That(window.Shows("SELECT 'history'")).IsFalse();
    });

    /// <summary>A changed named query is still that query after the application started again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoredEditorKeepsItsQuery()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("shop.db");
        await using (var created = await SourceFactory.OpenSqliteAsync(path, true, CancellationToken.None))
        {
            _ = await created.ExecuteAsync("CREATE TABLE items(id INTEGER)", CancellationToken.None);
        }

        var query = new SavedQuery(Revenue, "Reports", One, path, "shop");
        await Interface.RunAsync(settings => settings with { Editors = [new(path, Revenue, Two, null, query)] }, async (_, view) =>
        {
            await view.Shell.Sources.OpenPathsAsync([path]);
            Dispatcher.UIThread.RunJobs();
            var page = (QueryPage)Array.Find((IPage[])[.. view.Shell.Pages.Items], static page => page is QueryPage { Title.Value.Text: Revenue })!;
            await Assert.That(page.Stored).IsEqualTo(query);
            await Assert.That(await page.Save!(page)).IsTrue();
            await Assert.That(page.Stored!.Sql).IsEqualTo(Two);
            await Assert.That(page.Title.Value.IsChanged).IsFalse();
        });
    }

    /// <summary>Stores the text of an editor with a name.</summary>
    /// <param name="window">Application.</param>
    /// <param name="name">Name.</param>
    /// <returns>Completion of the dialog.</returns>
    private static async Task SaveAsync(QueryWindow window, string name)
    {
        window.Shell.Pages.Activate(window.Page);
        var saving = window.Shell.Commands.RunAsync(SaveQuery);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.Shell.Dialogs).Text = name;
        await window.AnswerAsync("Save query");
        await saving;
    }

    /// <summary>Runs a named query from the palette.</summary>
    /// <param name="window">Application.</param>
    /// <param name="title">Entry of the palette.</param>
    /// <returns>The first value of the result.</returns>
    /// <exception cref="InvalidOperationException">The palette has no such entry.</exception>
    private static async Task<object?> RunAsync(QueryWindow window, string title)
    {
        foreach (var entry in window.Shell.Commands.Entries(window.Shell.Target))
        {
            if (entry.Title != title)
            {
                continue;
            }

            await entry.Run();
            var page = (QueryPage)window.Shell.Pages.Current!;
            await Interface.UntilAsync(() => !page.Query.Bar.IsRunning && page.Query.Current is { Phase.Value: not RunPhase.Running });
            return page.Query.Current!.Rows?.Cell(0, 0);
        }

        throw new InvalidOperationException($"There is no {title}.");
    }
}
