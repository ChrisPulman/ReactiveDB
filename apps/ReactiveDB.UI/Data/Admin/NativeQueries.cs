// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Queries about a ReactiveDB database.</summary>
internal static class NativeQueries
{
    /// <summary>Title of the number of columns.</summary>
    internal const string ColumnCount = "Columns";

    /// <summary>Title of the number of indexes, which includes keys.</summary>
    internal const string IndexCount = "Indexes and keys";

    /// <summary>Title of the answer whether a table has a primary key.</summary>
    internal const string HasKey = "Primary key";

    /// <summary>Title of the answer whether an extension can be used.</summary>
    internal const string Loaded = "Loaded";

    /// <summary>Title of the reason why an extension cannot be used.</summary>
    internal const string Problem = "Problem";

    /// <summary>Title of the statement that creates an index.</summary>
    internal const string Statement = "SQL";

    /// <summary>Title of the answer whether a column has changes that the file does not hold yet.</summary>
    internal const string Changed = "Changed since the last merge";

    /// <summary>Gets the query that lists tables, those with the most rows first.</summary>
    internal static AdminQuery Tables { get; } = new(
        """
        SELECT schema_name, table_name, estimated_size, column_count, index_count, check_constraint_count, has_primary_key
        FROM reactivedb_tables() WHERE estimated_size IS NOT NULL
        ORDER BY estimated_size DESC, schema_name, table_name
        """,
        new(AdminNames.Schema),
        new(AdminNames.Table),
        new(AdminNames.Rows),
        new(ColumnCount),
        new(IndexCount),
        new("Checks"),
        new(HasKey, AdminFormat.YesNo));

    /// <summary>Gets the query that lists indexes and keys.</summary>
    internal static AdminQuery Indexes { get; } = new(
        """
        SELECT schema_name, table_name, index_name, expressions, is_unique, is_primary, sql
        FROM reactivedb_indexes() ORDER BY schema_name, table_name, is_primary DESC, index_name
        """,
        new(AdminNames.Schema),
        new(AdminNames.Table),
        new(AdminNames.Index),
        new(AdminNames.Columns),
        new("Unique", AdminFormat.YesNo),
        new(HasKey, AdminFormat.YesNo),
        new(Statement));

    /// <summary>Gets the query that lists limits and names, which apply until the database is closed.</summary>
    internal static AdminQuery Settings { get; } = new(
        "SELECT name, value, default_value, description FROM reactivedb_settings() ORDER BY lower(name)",
        new(AdminNames.Name),
        new(AdminNames.Value, AdminFormat.Id),
        new(AdminNames.Default, AdminFormat.Id),
        new(AdminNames.Description));

    /// <summary>Gets the query that lists the optional functions of ReactiveDB.</summary>
    internal static AdminQuery Extensions { get; } = new(
        """
        SELECT extension_name, extension_version, loaded, installed, array_to_string(capabilities, ', '), nullif(failure_code, 'None')
        FROM information_schema.extensions ORDER BY 1
        """,
        new(AdminNames.Name),
        new(AdminNames.Version, AdminFormat.Id),
        new(Loaded, AdminFormat.YesNo),
        new("Installed", AdminFormat.YesNo),
        new("Adds"),
        new(Problem));

    /// <summary>Gets the query that lists the variables of SET VARIABLE.</summary>
    internal static AdminQuery Variables { get; } = new(
        "SELECT name, value, logical_type FROM reactivedb_variables() ORDER BY name",
        new(AdminNames.Name),
        new(AdminNames.Value, AdminFormat.Id),
        new("Type"));

    /// <summary>Gets the query that lists the statements of PREPARE.</summary>
    internal static AdminQuery Prepared { get; } = new(
        "SELECT name, statement FROM reactivedb_prepared_statements() ORDER BY name",
        new(AdminNames.Name),
        new(AdminNames.Statement));

    /// <summary>Gets the query that counts views.</summary>
    internal static AdminQuery Views { get; } = new("SELECT count(*) FROM reactivedb_views()", new AdminColumn("Views"));

    /// <summary>Gets the query that counts sequences.</summary>
    internal static AdminQuery Sequences { get; } = new("SELECT count(*) FROM reactivedb_sequences()", new AdminColumn("Sequences"));

    /// <summary>Gets the query about the library, its build and the platform.</summary>
    internal static AdminQuery Version { get; } = new("PRAGMA version", new("ReactiveDB version"), new("Source"), new("Platform"));

    /// <summary>Creates the query about the stored segments of a table.</summary>
    /// <param name="table">Quoted name of the table.</param>
    /// <returns>The query.</returns>
    internal static AdminQuery Segments(string table) => new(
        $"""
        SELECT column_id + 1, column_name, segment_type, count(*), sum(count), compression, max(CAST(persistent AS INTEGER)), max(CAST(has_updates AS INTEGER))
        FROM pragma_storage_info('{table.Replace("'", "''", StringComparison.Ordinal)}')
        GROUP BY column_id, column_name, segment_type, compression ORDER BY 1
        """,
        new("Position"),
        new("Column"),
        new("Type"),
        new("Segments"),
        new("Values"),
        new("Compression"),
        new("On disk", AdminFormat.YesNo),
        new(Changed, AdminFormat.YesNo));
}
