// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Questions to a SQLite file.</summary>
internal static class SqliteQueries
{
    /// <summary>Title of the answer whether a setting is stored in the file.</summary>
    internal const string IsKept = "Stored in the file";

    /// <summary>Leaves out attached databases and the tables of SQLite itself. Full-text search keeps its internal tables under another type.</summary>
    private const string Own = "m.schema = 'main' AND m.name NOT LIKE 'sqlite\\_%' ESCAPE '\\'";

    /// <summary>Lists the indexes of every table.</summary>
    private const string Lists = $"FROM pragma_table_list() m JOIN pragma_index_list(m.name) i LEFT JOIN sqlite_schema s ON s.type = 'index' AND s.name = i.name WHERE m.type = 'table' AND {Own}";

    /// <summary>Gets the queries.</summary>
    internal static ServerQueries All { get; } = new(
        new(
            $"""
            SELECT sqlite_version(), (SELECT journal_mode FROM pragma_journal_mode()), (SELECT encoding FROM pragma_encoding()),
                (SELECT count(*) FROM pragma_table_list() m WHERE m.type IN ('table', 'virtual') AND {Own}), (SELECT count(*) {Lists}),
                (SELECT count(*) FROM sqlite_schema WHERE type = 'view'), (SELECT count(*) FROM sqlite_schema WHERE type = 'trigger')
            """,
            new("SQLite version"),
            new("Journal"),
            new("Encoding"),
            new("Tables"),
            new("Indexes"),
            new("Views"),
            new("Triggers")),
        new(
            $"""
            SELECT m.name, m.ncol, EXISTS (SELECT 1 FROM pragma_table_info(m.name) c WHERE c.pk > 0), (SELECT count(*) FROM pragma_index_list(m.name)), m.strict, m.wr, m.type
            FROM pragma_table_list() m WHERE m.type IN ('table', 'virtual') AND {Own} ORDER BY m.name
            """,
            new(AdminNames.Table),
            new("Columns"),
            new("Primary key", AdminFormat.YesNo),
            new("Indexes"),
            new("Strict types", AdminFormat.YesNo),
            new("Without row identity", AdminFormat.YesNo),
            new(AdminNames.Kind)),
        new(
            $"""
            SELECT m.name, i.name, (SELECT group_concat(COALESCE(name, 'expression'), ', ') FROM pragma_index_info(i.name)), i."unique",
                CASE i.origin WHEN 'pk' THEN 'Primary key' WHEN 'u' THEN 'Unique constraint' ELSE '{AdminNames.OwnIndex}' END, i.partial, s.sql {Lists} ORDER BY 1, 2
            """,
            new(AdminNames.Table),
            new(AdminNames.Index),
            new(AdminNames.Columns),
            new("Unique", AdminFormat.YesNo),
            new(AdminNames.Origin),
            new("With a condition", AdminFormat.YesNo),
            new(AdminNames.Definition)),
        new(
            $"""
            SELECT NULL, m.name, i.name, (SELECT group_concat(part, char(31)) FROM (SELECT COALESCE(x.name, 'expression of ' || i.name) || CASE x."desc" WHEN 1 THEN ' DESC' ELSE '' END
                || CASE x.coll WHEN 'BINARY' THEN '' ELSE ' ' || x.coll END AS part FROM pragma_index_xinfo(i.name) x WHERE x.key = 1 ORDER BY x.seqno)),
                i."unique", i.origin <> 'c', NULL, CASE i.partial WHEN 1 THEN i.name ELSE '' END {Lists}
            """),
        new(
            """
            SELECT 'free', (SELECT freelist_count FROM pragma_freelist_count()) * (SELECT page_size FROM pragma_page_size()), (SELECT page_count
                FROM pragma_page_count()) * (SELECT page_size FROM pragma_page_size())
            UNION ALL SELECT 'unanalyzed', count(DISTINCT tbl_name), 0 FROM sqlite_schema WHERE type = 'index' AND sql IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sqlite_schema
                WHERE name = 'sqlite_stat1')
            """),
        new(
            """
            SELECT 'journal_mode', journal_mode, 1, 'How changes are protected against a crash. wal lets others read while one program writes.' FROM pragma_journal_mode()
            UNION ALL SELECT 'auto_vacuum', auto_vacuum, 1, 'Whether free pages return to the disk: 0 never, 1 after each change, 2 on request. Changing it writes the whole file again.'
                FROM pragma_auto_vacuum()
            UNION ALL SELECT 'page_size', page_size, 1, 'Bytes in each page of the file, a power of two from 512 to 65536. Changing it writes the whole file again. Not possible in wal mode.'
                FROM pragma_page_size()
            UNION ALL SELECT 'user_version', user_version, 1, 'Number that applications use to remember which version of their tables the file has.' FROM pragma_user_version()
            UNION ALL SELECT 'application_id', application_id, 1, 'Number that tells which application the file belongs to.' FROM pragma_application_id()
            UNION ALL SELECT 'encoding', encoding, 0, 'How text is stored. It is fixed when the first table is created.' FROM pragma_encoding()
            UNION ALL SELECT 'foreign_keys', foreign_keys, 0, 'Whether references between tables are checked when rows change.' FROM pragma_foreign_keys()
            UNION ALL SELECT 'synchronous', synchronous, 0, 'How often SQLite waits for the disk: 0 never, 1 at important moments, 2 after every change, 3 also for the folder.'
                FROM pragma_synchronous()
            UNION ALL SELECT 'cache_size', cache_size, 0, 'Memory for pages. A negative number is KiB, a positive number is pages.' FROM pragma_cache_size()
            UNION ALL SELECT 'busy_timeout', timeout, 0, 'Milliseconds to wait for a file that another program has locked.' FROM pragma_busy_timeout()
            UNION ALL SELECT 'temp_store', temp_store, 0, 'Where temporary tables are kept: 0 default, 1 in a file, 2 in memory.' FROM pragma_temp_store()
            UNION ALL SELECT 'secure_delete', secure_delete, 0, 'Whether deleted content is overwritten with zeros.' FROM pragma_secure_delete()
            """,
            new(AdminNames.Name),
            new(AdminNames.Value, AdminFormat.Id),
            new(IsKept, AdminFormat.YesNo),
            new(AdminNames.Description))) { Extensions = new("SELECT compile_options FROM pragma_compile_options() ORDER BY 1", new AdminColumn("Feature")) };
}
