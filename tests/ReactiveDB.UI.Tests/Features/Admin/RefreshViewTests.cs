// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Npgsql;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Admin;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Admin;

/// <summary>Refreshes a materialized view with real buttons.</summary>
public sealed class RefreshViewTests
{
    /// <summary>View of the examples.</summary>
    private const string Totals = "Totals";

    /// <summary>Table with a materialized view that has no rows yet.</summary>
    private const string Script = """
        CREATE TABLE sales (id INTEGER PRIMARY KEY, amount INTEGER); INSERT INTO sales VALUES (1, 5);
        CREATE MATERIALIZED VIEW "Totals" AS SELECT id, amount FROM sales WITH NO DATA; CREATE VIEW plain AS SELECT * FROM sales;
        """;

    /// <summary>The first refresh fills the view, and with a unique index others can keep reading it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RowsAreReadAgain()
    {
        await using var scope = await AdminDatabase.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var item = CatalogEntries.Relation(Totals, scope.Schema, null, CatalogEntries.StoredView);
            var section = (DataSection)shell.OpenTable(session, item, SectionIds.Data)!.Current!;
            await Assert.That(await RefreshAsync(shell, session, item)).IsEqualTo("REFRESH MATERIALIZED VIEW \"public\".\"Totals\";");
            await Interface.UntilAsync(() => section.Rows?.Rows.Count == 1);

            _ = await scope.Session.ExecuteAsync("CREATE UNIQUE INDEX ux ON \"Totals\" (id); INSERT INTO sales VALUES (2, 6)", CancellationToken.None);
            await Assert.That(await RefreshAsync(shell, session, item)).IsEqualTo("REFRESH MATERIALIZED VIEW CONCURRENTLY \"public\".\"Totals\";");
            await Interface.UntilAsync(() => section.Rows?.Rows.Count == 1 + 1);
            await Interface.ReportsAsync(shell.Work, "Totals was refreshed.");
        });
    }

    /// <summary>The command belongs to materialized views only, which cannot have triggers.</summary>
    /// <param name="type">Type in the catalog.</param>
    /// <param name="isOffered">Whether the command is offered.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(CatalogEntries.StoredView, true)]
    [Arguments("VIEW", false)]
    [Arguments("TABLE", false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OnlyMaterializedViewsOfferIt(string type, bool isOffered) => Interface.RunAsync(async view =>
    {
        var item = CatalogEntries.Relation(Totals, null, null, type);
        var command = view.Shell.Commands.Find(CommandNames.RefreshView)!;
        var settings = new NpgsqlConnectionStringBuilder { Host = "localhost" };
        await using var session = new ProviderSession(ProviderDialect.PostgreSql, settings.ConnectionString, Totals, string.Empty, true);
        await Assert.That(command.Applies(new(view.Shell, null, item))).IsEqualTo(isOffered);
        await Assert.That(command.Accepts(session)).IsFalse();
        await using var writable = new ProviderSession(ProviderDialect.PostgreSql, settings.ConnectionString, Totals, string.Empty);
        await Assert.That(view.Shell.Commands.Find("new-trigger")!.Applies(new(view.Shell, writable, item))).IsEqualTo(!isOffered);
    });

    /// <summary>Runs the command and confirms its dialog.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">View.</param>
    /// <returns>The statement that the dialog showed.</returns>
    private static async Task<string> RefreshAsync(AppShell shell, IDataSession session, CatalogItem item)
    {
        var done = shell.Commands.RunAsync(CommandNames.RefreshView, new(shell, session, item));
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        var preview = Interface.Find<TextBox>(shell.Dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box) == "SQL preview").Text ?? string.Empty;
        Interface.Click(shell.Dialogs, "Refresh");
        await done;
        return preview;
    }
}
