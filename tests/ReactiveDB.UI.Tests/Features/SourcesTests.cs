// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features;

/// <summary>Checks sources, their editors and the sample database.</summary>
public sealed class SourcesTests
{
    /// <summary>Text of an unsaved editor.</summary>
    private const string Unsaved = "SELECT 42 AS answer";

    /// <summary>File of a database.</summary>
    private const string DatabaseName = "shop.dbrx";

    /// <summary>Port of a server.</summary>
    private const int Port = 5432;

    /// <summary>Longest creation of the sample on a busy machine.</summary>
    private static readonly TimeSpan SampleTime = TimeSpan.FromSeconds(15);

    /// <summary>The sample has related tables with places, sales of every store and measurements over time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SampleHasUsefulData()
    {
        using var limit = new CancellationTokenSource(SampleTime);
        await using var session = await SampleShop.CreateAsync(1, limit.Token);
        await Assert.That(await CountAsync("SELECT count(*) FROM (SELECT DISTINCT store_id FROM orders) t")).IsEqualTo("8");
        await Assert.That(await CountAsync("SELECT count(*) FROM sales_by_store WHERE revenue > 0")).IsEqualTo("8");
        await Assert.That(await CountAsync("SELECT count(*) FROM stores WHERE longitude BETWEEN -180 AND 180 AND latitude BETWEEN -90 AND 90")).IsEqualTo("8");
        await Assert.That(await CountAsync("SELECT count(*) FROM order_lines l LEFT JOIN products p ON p.id = l.product_id WHERE p.id IS NULL")).IsEqualTo("0");
        await Assert.That(await CountAsync("SELECT count(*) FROM readings")).IsEqualTo("24000");

        async Task<string?> CountAsync(string sql)
        {
            var result = await session.ExecuteAsync(sql, limit.Token);
            string? text = null;
            await foreach (var row in result.Rows!.Rows.WithCancellation(limit.Token))
            {
                text = row[0]?.ToString();
            }

            return text;
        }
    }

    /// <summary>An unsaved editor returns when its database is opened again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsavedEditorsReturn()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(DatabaseName);
        IReadOnlyList<SavedEditor>? editors = null;
        await Interface.RunAsync(async (application, view) =>
        {
            var session = await CreateAsync(view.Shell, path);
            view.Shell.OpenEditor!(session, string.Empty, null);
            Interface.Type(view, Unsaved);
            await Assert.That(view.Shell.Pages.Current!.Title.Value.IsChanged).IsTrue();
            await Assert.That(await view.Shell.CanCloseAsync()).IsTrue();
            editors = application.Settings!.State.Value.Editors;
        });
        await Assert.That(editors!.Count).IsEqualTo(1);
        await Interface.RunAsync(settings => settings with { Editors = editors }, async (_, view) =>
        {
            await view.Shell.Sources.OpenPathsAsync([path]);
            await Interface.UntilAsync(() => view.Shell.Pages.Items.Count != 0);
            var page = (QueryPage)view.Shell.Pages.Items[0];
            await Assert.That(page.Sql).IsEqualTo(Unsaved);
            await Assert.That(page.Title.Value.IsChanged).IsTrue();
        });
    }

    /// <summary>The text of an editor is kept without a question when its source closes, and returns with the source, also when other editors were used meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosedSourcesKeepTheirEditors()
    {
        using var directory = new TemporaryDirectory();
        var (path, other) = (directory.File(DatabaseName), directory.File("other.dbrx"));
        await Interface.RunAsync(async view =>
        {
            var session = await CreateAsync(view.Shell, path);
            view.Shell.OpenEditor!(session, string.Empty, null);
            Interface.Type(view, Unsaved);
            await Assert.That(await view.Shell.Sources.CloseAsync(session)).IsTrue();
            await Assert.That(view.Shell.Pages.Items.Count).IsEqualTo(0);
            var second = await CreateAsync(view.Shell, other);
            view.Shell.OpenEditor!(second, string.Empty, null);
            Interface.Type(view, "SELECT 2");
            await Assert.That(await view.Shell.Sources.CloseAsync(second)).IsTrue();
            await view.Shell.Sources.OpenPathsAsync([path]);
            await Interface.UntilAsync(() => view.Shell.Pages.Items.Count != 0);
            await Assert.That(((QueryPage)view.Shell.Pages.Items[0]).Sql).IsEqualTo(Unsaved);
            await Assert.That(Array.FindAll([.. view.Shell.Pages.Items], static page => page is QueryPage).Length).IsEqualTo(1);
        });
    }

    /// <summary>The editors of a deleted database do not open for a new one with the same path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NewDatabasesStartWithoutEditors()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(DatabaseName);
        await Interface.RunAsync(settings => settings with { Editors = [new(path, "Query 1", Unsaved)] }, async (_, view) =>
        {
            var creating = view.Shell.Commands.RunAsync(CommandIds.NewDatabase);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            FormKeys.Enter(view, "Database file", path);
            Interface.Press(view, PhysicalKey.Enter);
            await creating;
            await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
            await Assert.That(Array.Exists([.. view.Shell.Pages.Items], static page => page is QueryPage { Sql: Unsaved })).IsFalse();
            await Assert.That(view.Shell.Settings.State.Value.Editors).IsEmpty();
        });
    }

    /// <summary>Two windows keep the unsaved editors of each other, whichever closes last.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WindowsKeepTheEditorsOfEachOther() => Interface.RunAsync(static async _ =>
    {
        using var directory = new TemporaryDirectory();
        var file = directory.File("settings.json");
        await using (var first = AppShell.Create(new(file)))
        {
            await using var second = AppShell.Create(new(file));
            foreach (var (shell, name) in new[] { (first, "one.dbrx"), (second, "two.dbrx") })
            {
                shell.OpenEditor!(await CreateAsync(shell, directory.File(name)), string.Empty, null);
                ((QueryPage)shell.Pages.Current!).Query.Editor.Buffer.Insert(Unsaved);
                await Assert.That(shell.Pages.Current!.Title.Value.IsChanged).IsTrue();
            }

            await first.DisposeAsync();
        }

        using var restarted = new SettingsStore(file);
        await Assert.That(restarted.State.Value.Editors!.Count).IsEqualTo(1 + 1);
    });

    /// <summary>Two windows that use the same database keep the unsaved editors of each other, and an editor that opens again is not stored twice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WindowsShareADatabase() => Interface.RunAsync(static async _ =>
    {
        using var directory = new TemporaryDirectory();
        var file = directory.File("settings.json");
        var database = directory.File("shared.db");
        await (await SourceFactory.OpenSqliteAsync(database, true, CancellationToken.None)).DisposeAsync();
        await using (var first = AppShell.Create(new(file)))
        {
            await using var second = AppShell.Create(new(file));
            foreach (var (shell, sql) in new[] { (first, Unsaved), (second, "SELECT 43") })
            {
                var session = await SourceFactory.OpenSqliteAsync(database, false, CancellationToken.None);
                await shell.Sources.AddAsync(session, null);
                shell.OpenEditor!(session, string.Empty, null);
                ((QueryPage)shell.Pages.Current!).Query.Editor.Buffer.Insert(sql);
            }

            await first.DisposeAsync();
        }

        await using (var again = AppShell.Create(new(file)))
        {
            await again.Sources.AddAsync(await SourceFactory.OpenSqliteAsync(database, false, CancellationToken.None), null);
            await Assert.That(string.Join(';', Array.ConvertAll([.. again.Pages.Items], static page => ((QueryPage)page).Sql))).IsEqualTo($"{Unsaved};SELECT 43");
            ((QueryPage)again.Pages.Items[0]).Query.Editor.Buffer.Insert("-- ");
        }

        using var restarted = new SettingsStore(file);
        await Assert.That(restarted.State.Value.Editors!.Count).IsEqualTo(1 + 1);
    });

    /// <summary>A recent file that no longer exists is explained and can be removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingRecentFileIsExplained() => Interface.RunAsync(
        static settings => settings.WithRecent(new(string.Empty, "/missing/old.dbrx")),
        static async (application, view) =>
        {
            await Interface.UntilAsync(() => HasText(view, "not found"));
            Interface.Click(view.Shell.Pages, "Remove old.dbrx from this list");
            await Assert.That(application.Settings!.State.Value.Recent).IsEmpty();
            await Assert.That(HasText(view, "not found")).IsFalse();
        });

    /// <summary>Recent servers that differ only in the port, the user or a setting can be told apart.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecentServersCanBeToldApart() => Interface.RunAsync(
        static settings => settings
            .WithRecent(new("PostgreSQL", "db.example.com", Port, "shop"))
            .WithRecent(new("PostgreSQL", "db.example.com", Port + 1, "shop", "reader", "Read Only=True;Timeout=5")),
        static async (_, view) =>
        {
            await Assert.That(HasText(view, "db.example.com:5432")).IsTrue();
            await Assert.That(HasText(view, "db.example.com:5433, reader, Read Only=True, Timeout=5")).IsTrue();

            // The Open menu shows only titles.
            var titles = view.Shell.Commands.Entries(view.Shell.Target).ConvertAll(static entry => entry.Title);
            await Assert.That(titles).Contains("PostgreSQL · shop, db.example.com:5432");
        });

    /// <summary>A second press while the sample is created does not create another one, but a later press does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SampleOpensOnce() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        await Task.WhenAll(shell.Commands.RunAsync(CommandIds.Sample), shell.Commands.RunAsync(CommandIds.Sample));
        await Assert.That(shell.Sources.Items.Count).IsEqualTo(1);
        await shell.Commands.RunAsync(CommandIds.Sample);
        await Assert.That(shell.Sources.Items.Count).IsEqualTo(1 + 1);
    });

    /// <summary>A table with an unusual name opens and its name is written so that the source understands it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RelationOpensOnce() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        await shell.Commands.RunAsync(CommandIds.Sample);
        await Interface.UntilAsync(() => shell.Explorer.Nodes.Count > 1);
        var session = shell.Sources.Items[0];
        var table = shell.Explorer.FindTable(session, "stores");
        await shell.OpenAsync(session, table);
        await shell.OpenAsync(session, table);
        await Assert.That(shell.Pages.Items.Count).IsEqualTo(1);
        await Assert.That(shell.Pages.Current).IsTypeOf<SectionPage>();
        await Assert.That(shell.Pages.Current!.Item).IsEqualTo(table);
        await Assert.That(shell.Explorer.Selected!.Item).IsEqualTo(table);
    });

    /// <summary>The menu for new objects starts with the parts of the open database, and lists the databases together below them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewMenuListsDatabasesTogether() => Interface.RunAsync(static async view =>
    {
        await view.Shell.Commands.RunAsync(CommandIds.Sample);
        var titles = view.Shell.Commands.Menu(CommandPlaces.NewMenu, view.Shell.Target).ConvertAll(static item => (item as Avalonia.Controls.MenuItem)?.Header as string ?? string.Empty);
        await Assert.That(titles[0]).StartsWith("New table");
        await Assert.That(string.Join('|', titles.FindAll(static title => title.Contains("database", StringComparison.Ordinal))))
            .IsEqualTo("New ReactiveDB database…|New in-memory database|New SQLite database…");

        // The databases stand below each other after the last part of the open database.
        var first = titles.IndexOf("New ReactiveDB database…");
        await Assert.That(titles[first + 1]).StartsWith("New in-memory database");
        await Assert.That(titles.FindIndex(static title => title.StartsWith("New schema", StringComparison.Ordinal))).IsLessThan(first);
    });

    /// <summary>Creates a database file with one table.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">File.</param>
    /// <returns>The open source.</returns>
    private static async Task<IDataSession> CreateAsync(AppShell shell, string path)
    {
        var session = await Task.Run(() => SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None));
        _ = await session.ExecuteAsync("CREATE TABLE items(id INTEGER)", CancellationToken.None);
        await shell.Sources.AddAsync(session, null);
        return session;
    }

    /// <summary>Reports whether a text is visible.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="text">Text.</param>
    /// <returns>Whether it is visible.</returns>
    private static bool HasText(MainView view, string text)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view))
        {
            if (visual is Avalonia.Controls.TextBlock { IsEffectivelyVisible: true } block && block.Text == text)
            {
                return true;
            }
        }

        return false;
    }
}
