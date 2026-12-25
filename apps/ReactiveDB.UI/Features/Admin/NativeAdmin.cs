// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Admin;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Administration of a ReactiveDB database.</summary>
internal static class NativeAdmin
{
    /// <summary>List of the stored parts of a table.</summary>
    internal const string SegmentsReport = "segments";

    /// <summary>List of settings.</summary>
    internal const string SettingsReport = "settings";

    /// <summary>Number of leading columns that identify an index: schema, table and name, followed by the columns of a key without a name.</summary>
    private const int IndexKeys = 4;

    /// <summary>Time between refreshes of the counters.</summary>
    private static readonly TimeSpan CounterInterval = TimeSpan.FromSeconds(5);

    /// <summary>Creates the administration of a database.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>Overview, lists and commands.</returns>
    internal static AdminProfile Create(AppShell shell, NativeSession session)
    {
        var sections = new Dictionary<string, IReadOnlyList<AdminReport>>
        {
            [AdminSections.Storage] = Storage(session),
            [AdminSections.Activity] = Activity(session),
            [AdminSections.Versions] = NativeVersions.Reports(session),
            [AdminSections.Settings] = Settings(session),
        };
        if (session.File is not null)
        {
            sections.Add(AdminSections.Backups, [Backups.Report(shell, session)]);
        }

        return new(
            Parts(session),
            sections,
            [
                CommandNames.SaveMemory, CommandNames.BackUp, CommandNames.MergeLog, CommandNames.Check, CommandNames.UpdateStatistics, CommandNames.ConvertFormat, CommandNames.CopyReport,
            ]);
    }

    /// <summary>Creates the parts of the overview.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Parts.</returns>
    private static OverviewPart[] Parts(NativeSession session) =>
    [
        new("Health", async token => new() { Findings = await NativeHealth.CheckAsync(session, token).ConfigureAwait(false), Empty = "No problems found." }) { IsWide = true },
        new("Size", async token => new() { Facts = await NativeHealth.SizeAsync(session, token).ConfigureAwait(false) }),
        new("Contents", async token => new() { Facts = await NativeHealth.ContentsAsync(session, token).ConfigureAwait(false) }),
        new("Largest tables", token => ReadTablesAsync(session, token)) { Report = NativeHealth.TablesReport, Open = TableActions.Open, IsWide = true },
    ];

    /// <summary>Reads the tables for the overview.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The largest tables.</returns>
    private static async Task<OverviewContent> ReadTablesAsync(NativeSession session, CancellationToken cancellationToken) => new()
    {
        Table = Summarize(await NativeReports.TablesAsync(session.Snapshot, cancellationToken).ConfigureAwait(false)),
        Empty = "This database has no tables yet.",
    };

    /// <summary>Keeps the columns that matter on the overview.</summary>
    /// <param name="table">List of tables.</param>
    /// <returns>Name, rows, estimated size, columns and keys.</returns>
    private static AdminTable Summarize(AdminTable table)
    {
        int[] kept =
        [
            table.Position(AdminNames.Table),
            table.Position(AdminNames.Rows),
            table.Position(NativeReports.EstimatedSize),
            table.Position(NativeQueries.ColumnCount),
            table.Position(AdminNames.Schema),
        ];
        return new(Array.ConvertAll(kept, index => table.Columns[index]), Array.ConvertAll(table.Rows, row => Array.ConvertAll(kept, index => row[index])));
    }

    /// <summary>Creates the lists about tables, indexes and files.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Lists.</returns>
    private static AdminReport[] Storage(NativeSession session) =>
    [
        new(
            NativeHealth.TablesReport,
            "Tables",
            "Every table with its exact number of rows. Sizes are estimated from the first rows of a table.",
            (_, token) => NativeReports.TablesAsync(session.Snapshot, token))
        {
            Keys = 1 + 1,
            Empty = "This database has no tables yet.",
            Actions =
            [
                TableActions.Open,
                new("Inspect storage", "Show how the columns of this table are stored", static target =>
                {
                    AdminWork.Show(target, AdminSections.Storage, SegmentsReport, TableActions.TableOf(target.Row));
                    return Task.CompletedTask;
                }),
                new("Update statistics", "Count the values of this table, which improves the estimates of query plans until the database is closed", AnalyzeAsync),
            ],
        },
        new("indexes", "Indexes", "Indexes and keys of every table. A key has no name of its own.", (_, token) => NativeQueries.Indexes.ReadAsync(session.Snapshot, token))
        {
            Keys = IndexKeys,
            Actions = session.IsReadOnly ? [TableActions.Open] : [TableActions.Open, TableActions.DropIndex],
        },
        new(
            NativeHealth.IndexReport,
            "Superfluous indexes",
            "Indexes whose work another index already does. Each index slows down changes and needs memory.",
            (_, token) => NativeReports.IndexAdviceAsync(session.Snapshot, token))
        {
            Keys = IndexKeys,
            Empty = "Every index is useful.",
            Actions = session.IsReadOnly ? [TableActions.Open] : [TableActions.DropIndex, TableActions.Open],
        },
        new(
            SegmentsReport,
            "Column storage",
            "How each column of a table is stored.",
            async (choice, token) =>
                (await NativeQueries.Segments(session.Dialect.Relation((CatalogItem)choice!)).ReadAsync(session.Snapshot, token).ConfigureAwait(false)).WithoutEmpty(NativeQueries.Changed))
        {
            ChoiceName = AdminNames.Table,
            Choices = async token => TableActions.Choices(await NativeQueries.Tables.ReadAsync(session.Snapshot, token).ConfigureAwait(false)),
            NoChoice = "This database has no tables.",
            Empty = "This table is empty.",
        },
        new("databases", "Databases", "This database and those attached to it.", (_, _) => Task.FromResult(NativeReports.Databases(session))),
    ];

    /// <summary>Creates the lists about running work.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Lists.</returns>
    private static AdminReport[] Activity(NativeSession session) =>
    [
        new(
            "minutes",
            "Queries and writes",
            "What ReactiveDB did in each minute of the last hour, including the reads of this application. Queries on attached databases and changes in memory are not counted.",
            static (_, _) => Task.FromResult(EngineActivity.Shared.Read())) { Every = CounterInterval, Empty = "Nothing happened in the last hour." },
        new("variables", "Variables", "Values set with SET VARIABLE. They are lost when the database is closed.", (_, token) => NativeQueries.Variables.ReadAsync(session.Snapshot, token))
        { Empty = "No variables are set." },
        new(
            "prepared",
            "Prepared statements",
            "Statements saved with PREPARE. They are lost when the database is closed.",
            (_, token) => NativeQueries.Prepared.ReadAsync(session.Snapshot, token))
        { Empty = "No statements are prepared." },
    ];

    /// <summary>Creates the lists about settings.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Lists.</returns>
    private static AdminReport[] Settings(NativeSession session) =>
    [
        new(
            SettingsReport,
            "Settings",
            "Limits and names that apply to every editor of this database until it is closed.",
            (_, token) => NativeSettings.ReadAsync(session, token))
        { Actions = NativeSettings.Actions },
        new(
            "extensions",
            "Extensions",
            "Additional functions. They are available until the database is closed.",
            async (_, token) => (await NativeQueries.Extensions.ReadAsync(session.Snapshot, token).ConfigureAwait(false)).WithoutEmpty(NativeQueries.Problem))
        {
            Actions = [new("Load", "Make the functions of this extension available until the database is closed", LoadAsync) { Applies = static row => !row.Flag(NativeQueries.Loaded) }],
        },
        new("engine", "Engine", "Version of ReactiveDB that this application contains.", (_, token) => NativeSettings.EngineAsync(session, token)),
    ];

    /// <summary>Updates the statistics of one table.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the update.</returns>
    private static async Task AnalyzeAsync(AdminTarget target)
    {
        var item = TableActions.TableOf(target.Row);
        var session = target.Context.Session;
        var sql = $"ANALYZE {session.Dialect.Relation(item)}";
        _ = await AdminWork.ExecuteAsync(target.Shell, session, $"Updating the statistics of {item.Name}", [sql], $"The statistics of {item.Name} are up to date.");
    }

    /// <summary>Loads an extension.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task LoadAsync(AdminTarget target)
    {
        var name = target.Row.Text(AdminNames.Name);
        if (await AdminWork.ExecuteAsync(target.Shell, target.Context.Session, $"Loading {name}", [$"INSTALL AND LOAD {name}"], $"The functions of {name} can be used now."))
        {
            target.Refresh();
        }
    }
}
