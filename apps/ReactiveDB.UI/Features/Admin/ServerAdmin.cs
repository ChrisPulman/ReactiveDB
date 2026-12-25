// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Administration of a SQLite file or a database server.</summary>
internal static class ServerAdmin
{
    /// <summary>List of databases.</summary>
    internal const string DatabasesReport = "databases";

    /// <summary>List of indexes that were never read.</summary>
    internal const string UnusedReport = "unused-indexes";

    /// <summary>List of locks.</summary>
    internal const string LocksReport = "locks";

    /// <summary>List of the slowest statements.</summary>
    internal const string StatementsReport = "statements";

    /// <summary>List of plans for finding rows.</summary>
    internal const string PlansReport = "plans";

    /// <summary>List of accounts.</summary>
    internal const string AccountsReport = "accounts";

    /// <summary>List of rights.</summary>
    internal const string RightsReport = "rights";

    /// <summary>Number of columns that identify a table: its schema and its name.</summary>
    private const int TableKeys = 2;

    /// <summary>Number of columns that identify an index.</summary>
    private const int IndexKeys = 3;

    /// <summary>Number of columns that identify rights.</summary>
    private const int RightKeys = 4;

    /// <summary>Time between refreshes of running work.</summary>
    private static readonly TimeSpan ActivityInterval = TimeSpan.FromSeconds(5);

    /// <summary>Creates the administration of a source.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>Overview, lists and commands.</returns>
    internal static AdminProfile Create(AppShell shell, ProviderSession session)
    {
        var queries = ServerQueries.For(session);
        var isFile = session.Provider == ProviderDialect.Sqlite;
        var sections = new Dictionary<string, IReadOnlyList<AdminReport>> { [AdminSections.Storage] = Storage(session, queries) };
        if (isFile)
        {
            sections.Add(AdminSections.Backups, [SqliteBackups.Report(shell, session)]);
        }
        else
        {
            sections.Add(AdminSections.Activity, Activity(session, queries));
            sections.Add(AdminSections.Access, Access(session, queries));
        }

        sections.Add(AdminSections.Settings, Settings(session, queries));
        return new(
            Parts(session, queries),
            sections,
            [CommandNames.BackUp, CommandNames.BackupCommand, CommandNames.Maintain, CommandNames.Check, CommandNames.UpdateStatistics, CommandNames.CopyReport]);
    }

    /// <summary>Reads the tables of a source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Tables, the largest first.</returns>
    internal static Task<AdminTable> TablesAsync(ProviderSession session, CancellationToken cancellationToken) => session.Provider == ProviderDialect.Sqlite
        ? SqliteReports.TablesAsync(session, cancellationToken)
        : ServerQueries.For(session).Tables.ReadAsync(session, cancellationToken);

    /// <summary>Creates the parts of the overview.</summary>
    /// <param name="session">Source.</param>
    /// <param name="queries">Its queries.</param>
    /// <returns>Parts in display order.</returns>
    private static List<OverviewPart> Parts(ProviderSession session, ServerQueries queries)
    {
        var parts = new List<OverviewPart>
        {
            new("Health", async token => new() { Findings = await queries.CheckAsync(session, token).ConfigureAwait(false), Empty = "No problems found." }) { IsWide = true },
            new(session.Provider == ProviderDialect.Sqlite ? "Contents" : "Server", async token => new()
            {
                Facts = AdminFact.From(await queries.Server.ReadAsync(session, token).ConfigureAwait(false)),
            }),
        };
        if (session.Provider == ProviderDialect.Sqlite)
        {
            parts.Add(new("Storage", async token => new() { Facts = await SqliteReports.StorageAsync(session, token).ConfigureAwait(false) }));
        }

        if (queries.Databases is { } databases)
        {
            parts.Add(new("Databases", async token => new() { Table = await databases.ReadAsync(session, token).ConfigureAwait(false), Empty = "This server has no databases." })
            {
                Report = DatabasesReport,
                Open = ServerActions.OpenDatabase,
            });
        }

        parts.Add(new("Largest tables", async token => new() { Table = Summarize(await TablesAsync(session, token).ConfigureAwait(false)), Empty = "This database has no tables yet." })
        {
            Report = NativeHealth.TablesReport,
            Open = TableActions.Open,
            IsWide = true,
        });
        return parts;
    }

    /// <summary>Puts the table in front of its schema, because the first column opens the table.</summary>
    /// <param name="table">List of tables.</param>
    /// <returns>The same rows.</returns>
    private static AdminTable Summarize(AdminTable table)
    {
        if (table.Position(AdminNames.Schema) != 0)
        {
            return table;
        }

        List<AdminColumn> columns = [table.Columns[1], table.Columns[0]];
        for (var index = columns.Count; index < table.Columns.Count; index++)
        {
            columns.Add(table.Columns[index]);
        }

        return new(columns, Array.ConvertAll(table.Rows, static row => (object?[])[row[1], row[0], .. row[(1 + 1)..]]));
    }

    /// <summary>Creates the lists about tables, indexes and databases.</summary>
    /// <param name="session">Source.</param>
    /// <param name="queries">Its queries.</param>
    /// <returns>Lists.</returns>
    private static List<AdminReport> Storage(ProviderSession session, ServerQueries queries)
    {
        var isFile = session.Provider == ProviderDialect.Sqlite;
        List<AdminAction> tableActions = [TableActions.Open];
        List<AdminAction> indexActions = [TableActions.Open];
        if (!session.IsReadOnly)
        {
            tableActions.Add(ServerActions.Maintain);
            indexActions.Insert(0, TableActions.DropIndex);
        }

        var tables = isFile ? "Tables with their exact number of rows, the largest first." : "Tables, the largest first. The numbers of rows are estimates of the server.";
        var reports = new List<AdminReport>
        {
            new(NativeHealth.TablesReport, "Tables", tables, (_, token) => TablesAsync(session, token))
            {
                Keys = isFile ? 1 : TableKeys,
                Empty = "This database has no tables yet.",
                Actions = tableActions,
            },
            new(HealthRules.IndexesReport, "Indexes", "Indexes and keys of every table.", (_, token) => queries.Indexes.ReadAsync(session, token))
            {
                Keys = isFile ? TableKeys : IndexKeys,
                Empty = "This database has no indexes yet.",
                Actions = indexActions,
            },
            new(
                NativeHealth.IndexReport,
                "Superfluous indexes",
                "Indexes whose work another index already does. Each index slows down changes and needs space.",
                (_, token) => queries.AdviseAsync(session, token)) { Keys = IndexKeys, Empty = "Every index is useful.", Actions = indexActions },
        };
        if (queries.Unused is { } unused)
        {
            const string text = "Indexes that no query has read since the server started to count. Keep those that are needed only at certain times, such as at the end of a year.";
            reports.Add(new(UnusedReport, "Unused indexes", text, (_, token) => unused.ReadAsync(session, token)) { Keys = IndexKeys, Empty = "Every index was used.", Actions = indexActions });
        }

        if (queries.Databases is { } databases)
        {
            reports.Add(new(DatabasesReport, "Databases", "Databases of this server. Open one to work with it beside this one.", (_, token) => databases.ReadAsync(session, token))
            {
                Actions = [ServerActions.OpenDatabase],
            });
        }

        if (isFile)
        {
            const string text = "How SQLite finds the rows of a table when a query filters by one column. A column without an index makes it read the whole table.";
            reports.Add(new(PlansReport, "Finding rows", text, (choice, token) => SqliteReports.PlansAsync(session, ((CatalogItem)choice!).Name, token))
            {
                ChoiceName = AdminNames.Table,
                Choices = async token => TableActions.Choices(await queries.Tables.ReadAsync(session, token).ConfigureAwait(false)),
                NoChoice = "This database has no tables.",
            });
        }

        return reports;
    }

    /// <summary>Creates the lists about running work.</summary>
    /// <param name="session">Server.</param>
    /// <param name="queries">Its queries.</param>
    /// <returns>Lists.</returns>
    private static List<AdminReport> Activity(ProviderSession session, ServerQueries queries)
    {
        var actions = session.IsReadOnly ? [] : ServerActions.OnSessions(queries);
        var reports = new List<AdminReport>();
        if (queries.Sessions is { } sessions)
        {
            const string text = "Connections to this server and what they are doing. A session without a duration is waiting for its program.";
            var note = sessions.Requirement.Length == 0 ? $"{text} Without special rights you see only your own." : text;
            reports.Add(new(HealthRules.SessionsReport, "Sessions", note, (_, token) => sessions.ReadAsync(session, token))
            {
                Every = ActivityInterval,
                Empty = "No other session is connected.",
                Actions = actions,
            });
        }

        if (queries.Locks is { } locks)
        {
            reports.Add(new(LocksReport, "Locks", "Sessions that hold or wait for a lock. Those that wait come first.", (_, token) => locks.ReadAsync(session, token))
            {
                Every = ActivityInterval,
                Empty = "Nobody is waiting for another session.",
                Actions = actions,
            });
        }

        if (queries.Statements is { } statements)
        {
            var values = session.Provider == ProviderDialect.SqlServer ? "They can contain values." : "Values are replaced by placeholders.";
            var text = $"Statements that needed the most time since the server started to count. {values}";
            reports.Add(new(StatementsReport, "Slowest statements", text, (_, token) => statements.ReadAsync(session, token)));
        }

        return reports;
    }

    /// <summary>Creates the lists about settings.</summary>
    /// <param name="session">Source.</param>
    /// <param name="queries">Its queries.</param>
    /// <returns>Lists.</returns>
    private static List<AdminReport> Settings(ProviderSession session, ServerQueries queries)
    {
        var isFile = session.Provider == ProviderDialect.Sqlite;
        var text = isFile
            ? "Settings of SQLite. Those that are stored in the file can be changed here. The others last for one connection, so set them at the start of a script."
            : "Settings of the server. Press Enter to see the complete text of one.";
        var reports = new List<AdminReport>
        {
            new(NativeAdmin.SettingsReport, "Settings", text, (_, token) => queries.Settings.ReadAsync(session, token)) { Actions = isFile && !session.IsReadOnly ? [ServerActions.ChangePragma] : [] },
        };
        if (queries.Extensions is { } extensions)
        {
            reports.Add(isFile
                ? new("features", "Features", "Options that this SQLite was built with.", (_, token) => extensions.ReadAsync(session, token))
                : new("extensions", "Extensions", "Extensions that the server offers for this database.", (_, token) => extensions.ReadAsync(session, token))
                {
                    Actions = session.IsReadOnly ? [] : [ServerActions.Install],
                });
        }

        return reports;
    }

    /// <summary>Creates the lists about accounts.</summary>
    /// <param name="session">Server.</param>
    /// <param name="queries">Its queries.</param>
    /// <returns>Lists.</returns>
    private static List<AdminReport> Access(ProviderSession session, ServerQueries queries)
    {
        var canChange = AccessSql.Supports(session);
        var reports = new List<AdminReport>();
        if (queries.Accounts is { } accounts)
        {
            var text = session.Provider == ProviderDialect.SqlServer
                ? "Users and roles of this database. An account of the server that cannot open the database is not listed."
                : "Accounts of the server and what they may do on the whole server.";
            reports.Add(new(AccountsReport, "Users and roles", text, (_, token) => accounts.ReadAsync(session, token))
            { Actions = canChange ? [AccessForms.NewUser, AccessForms.Grant] : [] });
        }

        if (queries.Rights is { } rights)
        {
            reports.Add(new(RightsReport, "Rights", "Who may do what with databases, schemas and tables.", (_, token) => rights.ReadAsync(session, token))
            {
                Keys = RightKeys,
                Actions = canChange ? [AccessForms.Grant, AccessForms.Revoke] : [],
            });
        }

        return reports;
    }
}
