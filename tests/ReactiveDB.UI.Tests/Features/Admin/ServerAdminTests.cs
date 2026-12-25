// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Admin;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Features.Admin;

/// <summary>Uses the administration of SQLite files and database servers with real keys and buttons.</summary>
public sealed class ServerAdminTests
{
    /// <summary>Table of the examples.</summary>
    private const string Items = "items";

    /// <summary>Script with a superfluous index.</summary>
    private const string Script = """
        CREATE TABLE items (id INTEGER PRIMARY KEY, a INTEGER, b VARCHAR(20)); INSERT INTO items VALUES (1, 2, 'x');
        CREATE INDEX ix_ab ON items (a, b); CREATE INDEX ix_a ON items (a);
        """;

    /// <summary>Longest name that every server accepts for an account.</summary>
    private const int NameLength = 20;

    /// <summary>Button that changes a setting.</summary>
    private const string Change = "Change…";

    /// <summary>Files that do not fit on the overview.</summary>
    private const int ManyFiles = 10;

    /// <summary>Width of a small window.</summary>
    private const double SmallWidth = 640;

    /// <summary>Height of a small window.</summary>
    private const double SmallHeight = 420;

    /// <summary>Every overview and every list of every section can be read and fits a small window.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task EveryListOpens(string adapter)
    {
        await using var scope = await AdminDatabase.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            Interface.Resize(view, SmallWidth, SmallHeight);
            var session = await scope.AnotherAsync();
            await view.Shell.Sources.AddAsync(session, null);
            var overview = await AdminPage.OverviewAsync(view, session);
            await Assert.That(AdminPage.TextOf(overview.View)).Contains("1 superfluous index").And.Contains(Items);
            await Assert.That(AdminPage.TextOf(overview.View).Contains("ncrypted", StringComparison.Ordinal)).IsEqualTo(adapter is not Servers.Sqlite);
            await Assert.That(string.Join('\n', LayoutCheck.Problems(overview.View))).IsEmpty();
            foreach (var (section, reports) in AdminProfiles.For(view.Shell, session)!.Sections)
            {
                foreach (var report in reports)
                {
                    var lists = await AdminPage.OpenAsync(view, session, section, report.Id);
                    var text = AdminPage.TextOf(lists.View);
                    await Assert.That(text).Contains(report.Text);
                    var isExplained = text.Contains(report.Empty, StringComparison.Ordinal) || text.Contains("does not collect", StringComparison.Ordinal);
                    await Assert.That(lists.Rows.Count != 0 || isExplained).IsTrue().Because($"{report.Id}: {text}");
                    await Assert.That(string.Join('\n', LayoutCheck.Problems(lists.View))).IsEmpty().Because(report.Id);
                }
            }
        });
    }

    /// <summary>A superfluous index is removed after a question.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task SuperfluousIndexIsRemoved(string adapter)
    {
        await using var scope = await AdminDatabase.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var session = await scope.AnotherAsync();
            await view.Shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Storage, NativeHealth.IndexReport);
            _ = lists.View.Focus();
            _ = lists.Grid.Focus();
            await Assert.That(lists.Rows[0].Text(IndexAdvice.KeptBy)).IsEqualTo("ix_ab");
            Interface.Click(lists.View, "Remove index…");
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Interface.Click(view.Shell.Dialogs, "Remove index");
            await Interface.UntilAsync(() => !lists.IsLoading && lists.Rows.Count == 0);
            await Assert.That(AdminPage.TextOf(lists.View)).Contains("Every index is useful.");
        });
    }

    /// <summary>The maintenance form shows the statement of the selected work and runs it on a table.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task MaintenanceRunsFromTheForm(string adapter)
    {
        await using var scope = await AdminDatabase.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var table = new CatalogItem(CatalogKind.Table, Items, scope.Schema);
            var done = shell.Commands.RunAsync(CommandNames.Maintain, new(shell, session, table));
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            await Assert.That(PreviewOf(shell)).Contains(Items);

            // An open list belongs to the dialog, so its keys select an entry and do not start the work.
            var work = Interface.Find<ComboBox>(shell.Dialogs);
            _ = work.Focus();
            var first = PreviewOf(shell);
            Interface.Press(view, PhysicalKey.Space);
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.Enter);
            await Assert.That(shell.Dialogs.IsOpen).IsTrue();
            await Assert.That(work.SelectedIndex).IsEqualTo(1);
            await Interface.UntilAsync(() => PreviewOf(shell) != first);
            Interface.Click(shell.Dialogs, "Run");
            await Interface.UntilAsync(() => shell.Work.Latest.Value.Text.Contains("has finished", StringComparison.Ordinal));
            if (shell.Dialogs.IsOpen)
            {
                Interface.Press(view, PhysicalKey.Escape);
            }

            await done;
            await shell.Commands.RunAsync(CommandNames.UpdateStatistics, new(shell, session));
            await Assert.That(shell.Work.Latest.Value.Text).Contains("up to date");
        });
    }

    /// <summary>A SQLite file is backed up, checked, listed and restored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqliteBackupIsRestored()
    {
        await using var scope = await AdminDatabase.OpenAsync(Servers.Sqlite);
        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Backups);
            Interface.Click(lists.View, "Back up…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Click(shell.Dialogs, "Back up");
            await Interface.UntilAsync(() => !lists.IsLoading && lists.Rows.Count == 1);
            await Assert.That(shell.Work.Latest.Value.Text).StartsWith("Backed up to");
            Interface.Click(lists.View, "Check");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            await Assert.That(AdminPage.TextOf(shell.Dialogs)).Contains("No errors found");
            Interface.Press(view, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !shell.Dialogs.IsOpen);
            Interface.Click(lists.View, "Restore…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Click(shell.Dialogs, "Restore");
            await Interface.UntilAsync(() => shell.Sources.Items.Count == 2);
            await Assert.That((await SqliteReports.TablesAsync((ProviderSession)shell.Sources.Items[1], CancellationToken.None)).Row(0).Text(AdminNames.Table)).IsEqualTo(Items);
        });
    }

    /// <summary>A setting that is stored in a SQLite file is changed, and one that belongs to a connection cannot be.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqliteSettingIsChanged()
    {
        await using var scope = await AdminDatabase.OpenAsync(Servers.Sqlite);
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Settings);
            lists.Grid.Select(FindRow(lists, AdminNames.Name, "foreign_keys"), 0);
            await Assert.That(Interface.Find<Button>(lists.View, static button => Interface.NameOf(button) == Change).IsEnabled).IsFalse();
            lists.Grid.Select(FindRow(lists, AdminNames.Name, "user_version"), 0);
            _ = lists.Grid.Focus();
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
            Interface.Type(view, "42");
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => !shell.Dialogs.IsOpen && !lists.IsLoading && lists.Rows[FindRow(lists, AdminNames.Name, "user_version")].Text(AdminNames.Value) == "42");
        });
    }

    /// <summary>Only indexes that were created on their own can be removed.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task KeysCannotBeRemoved(string adapter)
    {
        await using var scope = await AdminDatabase.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync("CREATE TABLE items (id VARCHAR(20) PRIMARY KEY, a INTEGER); CREATE INDEX ix_a ON items (a);", CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var session = await scope.AnotherAsync();
            await view.Shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Storage, HealthRules.IndexesReport);
            await Assert.That(lists.Rows.Count).IsEqualTo(1 + 1);
            for (var index = 0; index < lists.Rows.Count; index++)
            {
                lists.Grid.Select(index, 0);
                var isRemovable = Interface.Find<Button>(lists.View, static button => Interface.NameOf(button) == "Remove index…").IsEnabled;
                await Assert.That(isRemovable).IsEqualTo(lists.Rows[index].Text(AdminNames.Index) == "ix_a").Because(lists.Rows[index].Describe());
            }
        });
    }

    /// <summary>Settings of a SQLite file that need a compaction are stored, and the list shows the new value.</summary>
    /// <param name="name">Setting.</param>
    /// <param name="value">New value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("auto_vacuum", "1")]
    [Arguments("page_size", "8192")]
    public async Task SqliteLayoutIsChanged(string name, string value)
    {
        await using var scope = await AdminDatabase.OpenAsync(Servers.Sqlite);
        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Settings);
            lists.Grid.Select(FindRow(lists, AdminNames.Name, name), 0);
            _ = lists.Grid.Focus();
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
            Interface.Type(view, value);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => !shell.Dialogs.IsOpen && !lists.IsLoading && shell.Work.Items.Value.Count == 0);
            await Assert.That(lists.Rows[FindRow(lists, AdminNames.Name, name)].Text(AdminNames.Value)).IsEqualTo(value);
        });
    }

    /// <summary>The backup command signs in with the complete account, also when its name contains the character before the computer.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task BackupCommandNamesTheAccount(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var name = $"me@{Guid.NewGuid():N}"[..NameLength];
        var account = new NewAccount(name, "%", $"P {Guid.NewGuid():N}", false, false);
        var user = adapter is Servers.MySql ? $"'{name}'@'%'" : scope.Session.Provider.Quote(name);
        _ = await scope.Session.ExecuteAsync(AccessSql.Create(scope.Session, account, false), CancellationToken.None);
        if (adapter is Servers.MySql)
        {
            _ = await scope.Session.ExecuteAsync($"GRANT SELECT ON {scope.Schema}.* TO {user}", CancellationToken.None);
        }

        try
        {
            await Interface.RunAsync(async view =>
            {
                var shell = view.Shell;
                var session = await scope.AnotherAsync(name, account.Password);
                await shell.Sources.AddAsync(session, null);
                var done = shell.Commands.RunAsync(CommandNames.BackupCommand, new(shell, session));
                await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
                Interface.Click(shell.Dialogs, "Show command");
                if (adapter is Servers.SqlServer)
                {
                    // The server itself writes the backup, so the statement names no account. This one sees no files either.
                    await done;
                    await Assert.That(Interface.Find<QueryView>(view).Sql).StartsWith($"BACKUP DATABASE [{scope.Details.Database}] ").And.DoesNotContain(name).And.DoesNotContain("MOVE");
                    return;
                }

                await Interface.UntilAsync(() => AdminPage.TextOf(shell.Dialogs).Contains("Command to restore the backup", StringComparison.Ordinal));
                var command = Interface.Find<TextBox>(shell.Dialogs).Text;
                Interface.Press(view, PhysicalKey.Escape);
                await done;
                await Assert.That(command).Contains($"={name} ");
            });
        }
        finally
        {
            _ = await scope.Session.ExecuteAsync(AdminDatabase.RemovalSql(adapter, user), CancellationToken.None);
        }
    }

    /// <summary>A user is created and gets rights with the keyboard, and the list of rights shows them.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task UserIsCreatedAndGetsRights(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        var name = $"ui_{Guid.NewGuid():N}"[..NameLength];
        var user = adapter is Servers.MySql ? $"'{name}'@'%'" : name;
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Access, ServerAdmin.AccountsReport);
            Interface.Click(lists.View, "New user…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Type(view, name);
            _ = Interface.Find<TextBox>(shell.Dialogs, static box => box.PasswordChar != default).Focus();
            Interface.Type(view, "Secret 1");
            await Assert.That(PreviewOf(shell)).StartsWith(adapter is Servers.SqlServer ? "SET XACT_ABORT ON;" : "CREATE ").And.DoesNotContain("Secret");
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => !lists.IsLoading && FindRow(lists, AdminNames.User, user) >= 0);
            lists.Grid.Select(FindRow(lists, AdminNames.User, user), 0);
            Interface.Click(lists.View, "Give rights…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen && PreviewOf(shell).Contains(name, StringComparison.Ordinal));
            await Assert.That(PreviewOf(shell)).StartsWith("GRANT ").And.DoesNotContain("*.*");
            Interface.Click(shell.Dialogs, "Give rights");
            await Interface.UntilAsync(() => shell.Work.Latest.Value.Text.Contains("has the new rights", StringComparison.Ordinal));
            lists = await AdminPage.OpenAsync(view, session, AdminSections.Access, ServerAdmin.RightsReport);
            await Assert.That(FindRow(lists, AdminNames.User, user)).IsGreaterThanOrEqualTo(0);
        });
        _ = await scope.Session.ExecuteAsync(AdminDatabase.RemovalSql(adapter, user), CancellationToken.None);
    }

    /// <summary>A refused account keeps the form with its input, so that only the mistake has to be corrected.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task RefusedUserCanBeCorrected(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var name = $"ui_{Guid.NewGuid():N}"[..NameLength];
        var password = $"Aa1 {Guid.NewGuid():N}";
        _ = await scope.Session.ExecuteAsync(AccessSql.Create(scope.Session, new(name, "%", password, false, false), false), CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Access, ServerAdmin.AccountsReport);
            Interface.Click(lists.View, "New user…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Type(view, name);
            _ = Interface.Find<TextBox>(shell.Dialogs, static box => box.PasswordChar != default).Focus();
            Interface.Type(view, "Secret 1");
            Interface.Press(view, PhysicalKey.Enter);
            var refusal = adapter is Servers.MySql ? "CREATE USER failed" : "already exists";
            await Interface.UntilAsync(() => Guides.GuidePages.Texts(shell.Dialogs).Contains(refusal, StringComparison.Ordinal) || !shell.Dialogs.IsOpen);
            await Assert.That(shell.Dialogs.IsOpen).IsTrue();
            await Assert.That(PreviewOf(shell)).Contains(name);
        });
        _ = await scope.Session.ExecuteAsync(AdminDatabase.RemovalSql(adapter, adapter is Servers.MySql ? $"'{name}'@'%'" : name), CancellationToken.None);
    }

    /// <summary>The backup command of a server is shown with the command that restores the backup.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task BackupCommandIsPrepared(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await scope.AnotherAsync();
            await shell.Sources.AddAsync(session, null);
            var done = shell.Commands.RunAsync(CommandNames.BackupCommand, new(shell, session));
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Click(shell.Dialogs, "Show command");
            if (adapter is Servers.SqlServer)
            {
                await done;
                await RestoreAsync(session, Interface.Find<QueryView>(view).Sql);
                return;
            }

            await Interface.UntilAsync(() => AdminPage.TextOf(shell.Dialogs).Contains("Command to restore the backup", StringComparison.Ordinal));
            var command = Interface.Find<TextBox>(shell.Dialogs).Text;
            await Assert.That(command).Contains("dump --host=").And.Contains(session.Name);
            Interface.Click(shell.Dialogs, "Copy the backup command");
            await done;
            await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo("The backup command was copied.");
        });
    }

    /// <summary>Another database of the server opens as a further source, and a second attempt shows the open one.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task OtherDatabaseBecomesSource(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var name = $"ui_test_{Guid.NewGuid():N}";
        _ = await scope.Session.ExecuteAsync($"CREATE DATABASE {name}", CancellationToken.None);
        try
        {
            await Interface.RunAsync(async view =>
            {
                var shell = view.Shell;
                var session = await scope.AnotherAsync();
                await shell.Sources.AddAsync(session, null);
                var lists = await AdminPage.OpenAsync(view, session, AdminSections.Storage, ServerAdmin.DatabasesReport);
                lists.Grid.Select(FindRow(lists, AdminNames.Name, name), 0);
                _ = lists.Grid.Focus();
                Interface.Press(view, PhysicalKey.Enter);
                await Interface.UntilAsync(() => shell.Sources.Items.Count == 2);
                await Assert.That(shell.Sources.Items[1].Name).IsEqualTo(name);
                _ = shell.OpenSource(session, AdminSections.Storage);
                _ = lists.Grid.Focus();
                Interface.Press(view, PhysicalKey.Enter);
                await Assert.That(shell.Sources.Items.Count).IsEqualTo(1 + 1);
            });
        }
        finally
        {
            // The explorer can still read names of the closed source.
            _ = await scope.Session.ExecuteAsync(adapter is Servers.SqlServer ? ServerSql.RemoveDatabase(name) : $"DROP DATABASE {name}", CancellationToken.None);
        }
    }

    /// <summary>The report is Markdown with the facts, remarks and tables of the source.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReportIsMarkdown(string adapter)
    {
        await using var scope = await AdminDatabase.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await Interface.RunAsync(async view =>
        {
            var session = scope.Session;
            var text = await ReportText.WriteAsync(session, AdminProfiles.For(view.Shell, session)!, new Progress<string>(), CancellationToken.None);
            await Assert.That(text).StartsWith($"# {session.Name}").And.Contains("## Health").And.Contains("- **1 superfluous index.**");
            await Assert.That(text).Contains("| ix_ab |").And.DoesNotContain("could not be read");
        });
    }

    /// <summary>A folder of files shows size, format and time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FolderShowsItsFiles()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("a.csv"), "x\n1\n");
        await File.WriteAllTextAsync(directory.File("b.json"), "[{\"x\":1},{\"x\":2}]");
        await Interface.RunAsync(async view =>
        {
            var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
            await view.Shell.Sources.AddAsync(session, null);
            var overview = await AdminPage.OverviewAsync(view, session);
            await Assert.That(AdminPage.TextOf(overview.View)).Contains("b.json").And.Contains("CSV").And.Contains("4 bytes");
            await Assert.That(AdminPage.TextOf(overview.View)).DoesNotContain("are shown");
            for (var index = 0; index < ManyFiles; index++)
            {
                await File.WriteAllTextAsync(directory.File($"{index}.txt"), "x");
            }

            overview.Refresh();
            await overview.Loading;
            await Assert.That(AdminPage.TextOf(overview.View)).Contains("8 of 12 rows are shown.");
        });
    }

    /// <summary>A waiting session names the one that blocks it, and ending that one lets it continue.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task BlockingSessionIsEnded(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync(Script, CancellationToken.None);
        await using var holder = scope.Session.OpenChannel();
        await foreach (var _ in holder.ExecuteAsync(ServerSql.For(adapter, "BEGIN; UPDATE items SET a = 9 WHERE id = 1;"), ExecutionOptions.Everything, CancellationToken.None))
        {
            // The open transaction keeps the lock of the row.
        }

        const string blocked = "UPDATE items SET a = 10 WHERE id = 1";
        var waiting = scope.Session.ExecuteAsync(blocked, CancellationToken.None).AsTask();
        await Interface.RunAsync(async view =>
        {
            var session = await scope.AnotherAsync();
            await view.Shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Activity, ServerAdmin.LocksReport);
            lists.Grid.Select(await WaitForStatementAsync(lists, blocked), 0);
            Interface.Click(lists.View, "End blocking session…");
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await Assert.That(AdminPage.TextOf(view.Shell.Dialogs)).Contains("which blocks others?");
            Interface.Click(view.Shell.Dialogs, "End session");
            await Interface.UntilAsync(() => waiting.IsCompleted && !lists.IsLoading);
            await Interface.ReportsAsync(view.Shell.Work, "was ended");
        });
        await Assert.That((await waiting).Affected).IsEqualTo(1);
    }

    /// <summary>A running statement is canceled after a question, which a session at rest does not offer.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task RunningStatementIsCanceled(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var mark = $"{Guid.NewGuid():N}";
        var slow = adapter switch
        {
            Servers.MySql => $"DO SLEEP(600), '{mark}'",
            Servers.SqlServer => $"WAITFOR DELAY '00:10:00' -- {mark}",
            _ => $"DO $$BEGIN PERFORM pg_sleep(600), '{mark}'; END$$",
        };
        var waiting = scope.Session.ExecuteAsync(slow, CancellationToken.None).AsTask();
        await Interface.RunAsync(async view =>
        {
            var session = await scope.AnotherAsync();
            await view.Shell.Sources.AddAsync(session, null);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Activity, HealthRules.SessionsReport);
            lists.Grid.Select(await WaitForStatementAsync(lists, slow), 0);
            await Assert.That(AdminPage.TextOf(lists.View)).Contains(slow);
            if (adapter is Servers.SqlServer)
            {
                // This server can only end a session together with its statement.
                await Assert.That(AdminPage.TextOf(lists.View)).DoesNotContain("Cancel statement");
                Interface.Click(lists.View, "End session…");
                await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
                Interface.Click(view.Shell.Dialogs, "End session");
                await Interface.UntilAsync(() => waiting.IsCompleted && !lists.IsLoading);
                await Assert.That(view.Shell.Work.Latest.Value.Text).Contains("was ended");
                return;
            }

            var cancel = Interface.Find<Button>(lists.View, static button => Interface.NameOf(button) == "Cancel statement…");
            await Assert.That(cancel.IsEnabled).IsTrue();
            Interface.Click(cancel);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Interface.Click(view.Shell.Dialogs, "Cancel statement");
            await Interface.UntilAsync(() => waiting.IsCompleted && !lists.IsLoading);
            await Interface.ReportsAsync(view.Shell.Work, "was canceled");
            _ = lists.Grid.Focus();
            for (var index = 0; index < lists.Rows.Count; index++)
            {
                lists.Grid.Select(index, 0);
                Interface.Press(view, PhysicalKey.ArrowLeft);
                await Assert.That(cancel.IsEnabled).IsEqualTo(lists.Rows[index][AdminNames.Duration] is not null);
            }
        });

        // PostgreSQL and SQL Server report the stopped statement as an error. MariaDB returns from SLEEP early.
        await Assert.That(waiting.Exception is not null).IsEqualTo(adapter is not Servers.MySql);
    }

    /// <summary>Runs the script that the backup form of SQL Server prepares, together with the part that restores the backup as another database.</summary>
    /// <param name="session">Server.</param>
    /// <param name="script">Script of the form.</param>
    /// <returns>Test completion.</returns>
    private static async Task RestoreAsync(ProviderSession session, string script)
    {
        var name = $"ui_test_{Guid.NewGuid():N}";
        var start = script.IndexOf("RESTORE DATABASE", StringComparison.Ordinal);
        var end = script.LastIndexOf("*/", StringComparison.Ordinal);
        try
        {
            _ = await session.ExecuteAsync(script, CancellationToken.None);
            await Assert.That(await session.DatabasesAsync(CancellationToken.None)).DoesNotContain(BackupCommands.NewDatabase);
            _ = await session.ExecuteAsync(script[start..end].Replace(BackupCommands.NewDatabase, name, StringComparison.Ordinal), CancellationToken.None);
            await Assert.That(await session.DatabasesAsync(CancellationToken.None)).Contains(name);
        }
        finally
        {
            // The statement names the file as the form suggests it, which is a file in the backup folder of the server.
            var file = script[script.IndexOf("N'", StringComparison.Ordinal)..(script.IndexOf(".bak'", StringComparison.Ordinal) + ".bak'".Length)];
            _ = await session.ExecuteAsync(
                $"""
                DROP DATABASE IF EXISTS {name};
                DECLARE @file nvarchar(4000) = CONCAT(CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(3000)), N'/', {file});
                EXEC master.sys.xp_delete_files @file
                """,
                CancellationToken.None);
        }
    }

    /// <summary>Reads a list again until it contains a statement.</summary>
    /// <param name="lists">List.</param>
    /// <param name="statement">Statement that another session runs.</param>
    /// <returns>The position of its row.</returns>
    private static async Task<int> WaitForStatementAsync(ReportSection lists, string statement)
    {
        await Interface.UntilAsync(() =>
        {
            if (lists.IsLoading || FindRow(lists, AdminNames.Statement, statement) >= 0)
            {
                return !lists.IsLoading;
            }

            Interface.Click(lists.View, "Refresh");
            return false;
        });
        return FindRow(lists, AdminNames.Statement, statement);
    }

    /// <summary>Reads the SQL that a form is going to run.</summary>
    /// <param name="shell">Application with an open form.</param>
    /// <returns>The preview.</returns>
    private static string PreviewOf(AppShell shell) =>
        Interface.Find<TextBox>(shell.Dialogs, static box => Avalonia.Automation.AutomationProperties.GetName(box) == "SQL preview").Text ?? string.Empty;

    /// <summary>Finds a row of a list.</summary>
    /// <param name="lists">List.</param>
    /// <param name="title">Column.</param>
    /// <param name="value">Value.</param>
    /// <returns>Its position, or -1.</returns>
    private static int FindRow(ReportSection lists, string title, string value)
    {
        for (var index = 0; index < lists.Rows.Count; index++)
        {
            if (lists.Rows[index].Text(title) == value)
            {
                return index;
            }
        }

        return -1;
    }
}
