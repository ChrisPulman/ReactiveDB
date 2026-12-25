// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data;

/// <summary>Writes the statements that store rows in a relational table.</summary>
/// <param name="dialect">Adapter.</param>
/// <param name="request">Destination and treatment of existing rows.</param>
/// <param name="types">CLR type of each column, used when its declared type is unknown.</param>
internal sealed class StoreScript(ProviderDialect dialect, StoreRequest request, Type[] types)
{
    /// <summary>Column that keeps the order of staged rows. SQLite numbers rows by itself.</summary>
    private const string Order = "reactivedb_order";

    /// <summary>Column that numbers staged rows with the same key.</summary>
    private const string Rank = "reactivedb_rank";

    /// <summary>Temporary table that receives rows before they are compared with stored ones.</summary>
    private const string StageName = "reactivedb_stage";

    /// <summary>Text between list items.</summary>
    private const string Separator = ", ";

    /// <summary>Text between conditions.</summary>
    private const string And = " AND ";

    /// <summary>Destination columns in row order.</summary>
    private readonly ColumnModel[] _columns = [.. request.Columns];

    /// <summary>Quoted key columns, which identify a row.</summary>
    private readonly string[] _key = Array.ConvertAll([.. request.Key], name => dialect.Quote(name));

    /// <summary>Gets the quoted destination.</summary>
    internal string Table { get; } = dialect.Relation(request.Table);

    /// <summary>Gets the temporary table.</summary>
    internal string Stage { get; } = dialect == ProviderDialect.SqlServer ? $"#{StageName}" : StageName;

    /// <summary>Gets a value indicating whether rows are compared with stored ones instead of being added directly.</summary>
    internal bool IsMerge => request.Conflict is not KeyConflict.Stop;

    /// <summary>Gets the quoted destination columns.</summary>
    internal string Columns { get; } = string.Join(Separator, Array.ConvertAll([.. request.Columns], column => dialect.Quote(column.Name)));

    /// <summary>Gets the declared types of the destination columns, which are empty when the values decide.</summary>
    internal string[] DeclaredTypes => Array.ConvertAll(_columns, static column => column.Type);

    /// <summary>Gets the names of columns whose missing values the source assigns.</summary>
    internal string[] Identities => Array.ConvertAll(Array.FindAll(_columns, static column => column.IsIdentity), static column => column.Name);

    /// <summary>Gets the names of columns whose missing values come from an identity or a sequence, such as the serial columns of PostgreSQL.</summary>
    internal string[] Numbered => Array.ConvertAll(Array.FindAll(_columns, Transfer.ColumnDefaults.IsNumbered), static column => column.Name);

    /// <summary>Gets the statement that lets SQL Server store given values in an identity column, or null when none is needed.</summary>
    internal string? AcceptIdentity => dialect == ProviderDialect.SqlServer && Identities.Length != 0 ? $"SET IDENTITY_INSERT {Table} ON" : null;

    /// <summary>Gets the statement that creates the destination.</summary>
    internal string Create
    {
        get
        {
            var definitions = new string[_columns.Length];
            for (var index = 0; index < definitions.Length; index++)
            {
                definitions[index] = Definition(_columns[index], types[index]);
            }

            var key = _key.Length == 0 ? string.Empty : $", PRIMARY KEY ({string.Join(Separator, _key)})";
            return $"CREATE TABLE {Table} ({string.Join(Separator, definitions)}{key}){dialect.TableOptions}";
        }
    }

    /// <summary>Gets the statement that removes every stored row.</summary>
    internal string Clear => $"DELETE FROM {Table}";

    /// <summary>Gets the statement that removes the destination.</summary>
    internal string Drop => $"DROP TABLE {Table}";

    /// <summary>Gets the script that creates the temporary table with the column types of the destination.</summary>
    internal string CreateStage
    {
        get
        {
            var select = $"SELECT {Columns} FROM {Table}";
            if (dialect == ProviderDialect.PostgreSql)
            {
                return $"CREATE TEMP TABLE {Stage} ON COMMIT DROP AS {select} WITH NO DATA; ALTER TABLE {Stage} ADD COLUMN {Order} bigint GENERATED ALWAYS AS IDENTITY";
            }

            if (dialect == ProviderDialect.MySql)
            {
                return $"CREATE TEMPORARY TABLE {Stage} ({Order} BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY) AS {select} LIMIT 0";
            }

            // Combining two queries keeps SQL Server from copying an identity column, of which a table can have only one.
            return dialect == ProviderDialect.SqlServer
                ? $"SELECT TOP 0 * INTO {Stage} FROM (SELECT TOP 0 {Columns} FROM {Table} UNION ALL SELECT TOP 0 {Columns} FROM {Table}) AS s; ALTER TABLE {Stage} ADD {Order} bigint IDENTITY"
                : $"CREATE TEMP TABLE {Stage} AS {select} WHERE 0";
        }
    }

    /// <summary>Gets the statement that gives stored rows the staged values of the same key, or null when they are kept.</summary>
    internal string? Update
    {
        get
        {
            var assignments = request.Conflict is KeyConflict.Update ? Assignments() : string.Empty;
            return assignments.Length == 0 ? null : Assign(assignments);
        }
    }

    /// <summary>Gets the statement that adds staged rows whose key is not stored.</summary>
    internal string Insert
    {
        get
        {
            var overriding = dialect == ProviderDialect.PostgreSql ? " OVERRIDING SYSTEM VALUE" : string.Empty;
            return $"INSERT INTO {Table} ({Columns}){overriding} SELECT {Columns} FROM {Staged()} WHERE NOT EXISTS (SELECT 1 FROM {Table} AS d WHERE {Match()}) ORDER BY s.{Order}";
        }
    }

    /// <summary>Writes the statement that changes stored rows.</summary>
    /// <param name="assignments">Assigned columns.</param>
    /// <returns>An UPDATE that joins the staged rows.</returns>
    private string Assign(string assignments)
    {
        if (dialect == ProviderDialect.MySql)
        {
            return $"UPDATE {Table} AS d JOIN {Staged()} ON {Match()} SET {assignments}";
        }

        return dialect == ProviderDialect.SqlServer
            ? $"UPDATE d SET {assignments} FROM {Table} AS d JOIN {Staged()} ON {Match()}"
            : $"UPDATE {Table} AS d SET {assignments} FROM {Staged()} WHERE {Match()}";
    }

    /// <summary>Writes one column definition.</summary>
    /// <param name="column">Column to create.</param>
    /// <param name="source">CLR type of its values.</param>
    /// <returns>Name, type and constraints.</returns>
    private string Definition(ColumnModel column, Type source)
    {
        var isKey = IsKey(column);
        var type = column.Type.Length == 0 ? dialect.TypeFor(source, isKey) : column.Type;
        var identity = column.IsIdentity ? dialect.Identity : string.Empty;
        var value = column.Default is { } expression && identity.Length == 0 ? $" DEFAULT {expression}" : string.Empty;
        return $"{dialect.Quote(column.Name)} {type}{identity}{(column.Required || isKey ? " NOT NULL" : string.Empty)}{value}";
    }

    /// <summary>Reports whether a column identifies rows.</summary>
    /// <param name="column">Destination column.</param>
    /// <returns>Whether it belongs to the key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsKey(ColumnModel column) => Array.IndexOf(_key, dialect.Quote(column.Name)) >= 0;

    /// <summary>Selects one staged row for each key: the first when stored rows are kept, otherwise the last. Rows without a complete key never match.</summary>
    /// <returns>A derived table named s.</returns>
    private string Staged()
    {
        var order = dialect == ProviderDialect.Sqlite ? "rowid" : Order;
        var missing = string.Concat(Array.ConvertAll(_key, static name => $" OR {name} IS NULL"));
        var direction = request.Conflict is KeyConflict.Update ? " DESC" : string.Empty;
        var ranked = $"SELECT {Columns}, {order} AS {Order}, ROW_NUMBER() OVER (PARTITION BY {string.Join(Separator, _key)} ORDER BY {order}{direction}) AS {Rank} FROM {Stage}";
        return $"(SELECT * FROM ({ranked}) AS r WHERE {Rank} = 1{missing}) AS s";
    }

    /// <summary>Compares the key of a stored and a staged row.</summary>
    /// <returns>A condition over d and s.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Match() => string.Join(And, Array.ConvertAll(_key, static name => $"d.{name} = s.{name}"));

    /// <summary>Assigns the staged values.</summary>
    /// <returns>Assignments, or an empty string when the table has only key columns.</returns>
    private string Assignments()
    {
        var target = dialect == ProviderDialect.MySql ? "d." : string.Empty;
        var changed = Array.FindAll(_columns, column => !IsKey(column) && !(column.IsIdentity && dialect == ProviderDialect.SqlServer));
        return string.Join(Separator, Array.ConvertAll(changed, column => $"{target}{dialect.Quote(column.Name)} = s.{dialect.Quote(column.Name)}"));
    }
}
