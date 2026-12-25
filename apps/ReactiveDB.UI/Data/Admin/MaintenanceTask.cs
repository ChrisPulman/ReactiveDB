// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>A statement that keeps tables of a relational source in order.</summary>
/// <param name="Title">What it does, in a few words.</param>
/// <param name="Text">What it is good for and what it costs.</param>
/// <param name="Table">Writes the statement for one table, or null when it works on the whole database only.</param>
/// <param name="Database">Statement for the whole database, or null when there is none.</param>
internal sealed record MaintenanceTask(string Title, string Text, Func<string, string>? Table, string? Database = null)
{
    /// <summary>What updating statistics is good for.</summary>
    private const string StatisticsText = "Count the values again, so that query plans fit the present data. Others can keep working.";

    /// <summary>Title of the task that updates statistics.</summary>
    private const string StatisticsTitle = "Update statistics";

    /// <summary>Title of the task that looks for damage.</summary>
    private const string CheckTitle = "Check for damage";

    /// <summary>Title of the task that builds indexes again.</summary>
    private const string IndexTitle = "Rebuild indexes";

    /// <summary>Tasks for SQLite.</summary>
    private static readonly MaintenanceTask[] Sqlite =
    [
        new("Compact the file", "Write the file again without unused space. It needs free disk space for a second copy, and nobody can change the file meanwhile.", null, "VACUUM"),
        new(StatisticsTitle, StatisticsText, static table => $"ANALYZE {table}", "ANALYZE"),
        new(IndexTitle, "Build indexes again, for example after a sort order has changed.", static table => $"REINDEX {table}", "REINDEX"),
        new("Merge the write-ahead log", "Move changes from the log into the file and empty the log.", null, "PRAGMA wal_checkpoint(TRUNCATE)"),
        new("Optimize", "Let SQLite decide which statistics are out of date and update only those.", null, "PRAGMA optimize"),
    ];

    /// <summary>Tasks for PostgreSQL.</summary>
    private static readonly MaintenanceTask[] PostgreSql =
    [
        new(
            "Vacuum",
            "Make the space of deleted rows usable again and update statistics. Others can keep working.",
            static table => $"VACUUM (ANALYZE) {table}",
            "VACUUM (ANALYZE)"),
        new(StatisticsTitle, StatisticsText, static table => $"ANALYZE {table}", "ANALYZE"),
        new(IndexTitle, "Build the indexes of a table again without unused space. Others can keep working.", static table => $"REINDEX TABLE CONCURRENTLY {table}"),
        new(
            "Rebuild tables",
            "Write tables again and give unused space back to the disk. It needs space for a second copy, and nobody can use a table meanwhile.",
            static table => $"VACUUM (FULL, ANALYZE) {table}",
            "VACUUM (FULL, ANALYZE)"),
    ];

    /// <summary>Tasks for MySQL and MariaDB, whose statements accept several tables.</summary>
    private static readonly MaintenanceTask[] MySql =
    [
        new(StatisticsTitle, StatisticsText, static table => $"ANALYZE TABLE {table}") { TakesSeveral = true },
        new(CheckTitle, "Read every row and index and report damage.", static table => $"CHECK TABLE {table}") { TakesSeveral = true },
        new(
            "Rebuild and compact",
            "Write tables again and give unused space back to the disk. It needs space for a second copy.",
            static table => $"OPTIMIZE TABLE {table}") { TakesSeveral = true },
    ];

    /// <summary>Tasks for SQL Server.</summary>
    private static readonly MaintenanceTask[] SqlServer =
    [
        new(StatisticsTitle, StatisticsText, static table => $"UPDATE STATISTICS {table}", "EXEC sp_updatestats"),
        new("Tidy indexes", "Put the pages of indexes in order. Others can keep working.", static table => $"ALTER INDEX ALL ON {table} REORGANIZE"),
        new(IndexTitle, "Build indexes again. Nobody can use the table meanwhile.", static table => $"ALTER INDEX ALL ON {table} REBUILD"),
        new(
            CheckTitle,
            "Read every page and report damage. It takes long for large databases.",
            static table => $"DBCC CHECKTABLE (N'{table.Replace("'", "''", StringComparison.Ordinal)}') WITH NO_INFOMSGS",
            "DBCC CHECKDB WITH NO_INFOMSGS"),
        new(
            "Compact the files",
            "Give unused space back to the disk. This mixes the pages of indexes, so tidy them afterwards. Others can keep working.",
            null,
            "DBCC SHRINKDATABASE (0) WITH NO_INFOMSGS"),
    ];

    /// <summary>Gets a value indicating whether one statement accepts several tables with commas between them. Otherwise each table gets its own.</summary>
    internal bool TakesSeveral { get; init; }

    /// <summary>Finds the task that updates statistics.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The task.</returns>
    internal static MaintenanceTask Statistics(ProviderSession session)
    {
        var tasks = For(session);
        foreach (var task in tasks)
        {
            if (task.Title == StatisticsTitle)
            {
                return task;
            }
        }

        return tasks[0];
    }

    /// <summary>Lists the tasks of a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Tasks, the most useful first.</returns>
    internal static IReadOnlyList<MaintenanceTask> For(ProviderSession session)
    {
        if (session.Provider == ProviderDialect.Sqlite)
        {
            return Sqlite;
        }

        if (session.Provider == ProviderDialect.PostgreSql)
        {
            return PostgreSql;
        }

        return session.Provider == ProviderDialect.SqlServer ? SqlServer : MySql;
    }

    /// <summary>Writes the statements.</summary>
    /// <param name="table">Quoted table, or an empty string for the whole database.</param>
    /// <param name="tables">Every quoted table, for sources whose statements have no form for the whole database.</param>
    /// <returns>One statement, or one for each table.</returns>
    /// <exception cref="InvalidOperationException">There is no table.</exception>
    internal List<string> Write(string table, List<string> tables)
    {
        if (Table is null || (table.Length == 0 && Database is not null))
        {
            return [Database ?? string.Empty];
        }

        if (table.Length != 0)
        {
            return [Table(table)];
        }

        if (tables.Count == 0)
        {
            throw new InvalidOperationException("This database has no tables.");
        }

        return TakesSeveral ? [Table(string.Join(", ", tables))] : tables.ConvertAll(new Converter<string, string>(Table));
    }
}
