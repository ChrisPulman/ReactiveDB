# Live database metadata

The live adapters expose provider catalog queries for migration planning and inspection. Supply a `RelationalDatabase` created by the appropriate `SqliteLive`, `PostgreSqlLive`, `MySqlLive` or `SqlServerLive` connection factory. See [Live databases](LiveDatabases.md) for connection ownership and provider setup.

All four adapters provide `SchemasAsync(database, token)`, `ViewsAsync(database, schema, token)`, and `TriggersAsync(database, tableName, schema, token)`. They also expose `IndexesAsync` and `ForeignKeysAsync` with the table and schema arguments. PostgreSQL, MySQL and SQL Server expose `IndexColumnsAsync(database, tableName, indexName, schema, token)`. SQLite's existing overload is `IndexColumnsAsync(database, indexName, schema, token)`. SQLite additionally offers `TableOptionsAsync(database, schema, token)` and `CheckForeignKeysAsync(database, tableName, schema, token)`.

Pass literal, unqualified names. The new methods validate required names before enumeration and reject null, whitespace or NUL-containing identifiers. MySQL alone permits a null schema to use the current database. Queries bind catalog filters as parameters. SQLite's schema-qualified catalog queries quote the schema identifier. Each method returns an `IAsyncEnumerable<IReadOnlyDictionary<string, object?>>` with case-insensitive keys, provider CLR values and C# null for database null. Enumerate or dispose each result to release its reader, command and connection. Cancellation and actual catalog visibility depend on the provider.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class LiveMetadataExample
{
    public static async Task InspectAsync(RelationalDatabase database, CancellationToken token)
    {
        await foreach (var index in PostgreSqlLive.IndexesAsync(database, "orders", "public", token))
        {
            Console.WriteLine($"{index["index_name"]}: unique={index["is_unique"]}, filter={index["filter_definition"]}");
        }

        await foreach (var key in PostgreSqlLive.ForeignKeysAsync(database, "orders", "public", token))
        {
            Console.WriteLine($"{key["constraint_name"]}: {key["column_name"]} -> {key["referenced_table"]}.{key["referenced_column"]}");
        }
    }
}
```

## Result columns

Aliases and provider values differ. The tables below list result keys by provider. Indexes return one row per index, index-column methods return ordered attributes, and foreign-key methods return ordered source/target column pairs. Nullable definitions and expression fields should be checked before use.

### SQLite

| Method | Keys |
| --- | --- |
| `SchemasAsync` | `sequence`, `schema_name`, `file_path` |
| `ViewsAsync` | `view_name`, `definition` |
| `TriggersAsync` | `trigger_name`, `table_name`, `definition` |
| `TableOptionsAsync` | `schema_name`, `table_name`, `table_type`, `column_count`, `without_rowid`, `is_strict` |
| `CheckForeignKeysAsync` | `table_name`, `row_id`, `parent_table`, `foreign_key_id` |
| `IndexesAsync` | `seq`, `name`, `unique`, `origin`, `partial` |
| `IndexColumnsAsync` | `seqno`, `cid`, `name`, `desc`, `coll`, `key` |
| `ForeignKeysAsync` | `id`, `seq`, `table`, `from`, `to`, `on_update`, `on_delete`, `match` |

`CheckForeignKeysAsync` reports existing violations. Enforcement and repair are separate operations. SQLite catalog results can include attached database paths, so treat `file_path` appropriately. Table options include `WITHOUT ROWID` and `STRICT` flags and require SQLite 3.37.0 or newer. The adapter qualifies pragma functions through `temp` so tables in the main or attached databases can share names such as `pragma_table_list`. Avoid creating temporary tables or views with those names on the discovery connection. A temporary object can still hide the corresponding function. Attachments are connection-local, so the factory must configure them on each connection. See [SQLite access](SqliteAccess.md) for the existing index and foreign-key helpers.

### PostgreSQL

| Method | Keys |
| --- | --- |
| `SchemasAsync` | `schema_name` |
| `ViewsAsync` | `table_schema`, `table_name`, `view_definition` |
| `TriggersAsync` | `trigger_schema`, `trigger_name`, `event_object_schema`, `event_object_table`, `event_manipulation`, `action_timing`, `action_statement` |
| `IndexesAsync` | `table_schema`, `table_name`, `index_name`, `is_unique`, `is_primary`, `is_valid`, `index_definition`, `filter_definition` |
| `IndexColumnsAsync` | `index_name`, `ordinal_position`, `column_name`, `expression`, `is_included` |
| `ForeignKeysAsync` | `constraint_name`, `ordinal_position`, `column_name`, `referenced_schema`, `referenced_table`, `referenced_column`, `on_update`, `on_delete` |

Index discovery uses PostgreSQL 11 or later for included attributes. Partial indexes can expose a filter definition.

### MySQL

| Method | Keys |
| --- | --- |
| `SchemasAsync` | `schema_name`, `default_character_set_name`, `default_collation_name` |
| `ViewsAsync` | `table_schema`, `table_name`, `view_definition`, `check_option`, `is_updatable`, `definer`, `security_type` |
| `TriggersAsync` | `trigger_schema`, `trigger_name`, `table_schema`, `table_name`, `event_manipulation`, `action_timing`, `action_orientation`, `action_statement`, `action_order` |
| `IndexesAsync` | `table_schema`, `table_name`, `index_name`, `non_unique`, `index_type`, `is_visible`, `index_comment` |
| `IndexColumnsAsync` | `table_schema`, `table_name`, `index_name`, `ordinal_position`, `column_name`, `index_expression`, `collation`, `prefix_length`, `is_nullable` |
| `ForeignKeysAsync` | `table_schema`, `table_name`, `constraint_name`, `ordinal_position`, `column_name`, `referenced_table_schema`, `referenced_table_name`, `referenced_column_name`, `position_in_unique_constraint`, `update_rule`, `delete_rule` |

Index expression metadata requires a MySQL server exposing `INFORMATION_SCHEMA.STATISTICS.EXPRESSION` (MySQL 8.0.13 or later). Check the selected server and provider for support of the catalog columns used by these queries.

### SQL Server

| Method | Keys |
| --- | --- |
| `SchemasAsync` | `schema_name` |
| `ViewsAsync` | `schema_name`, `view_name`, `definition` |
| `TriggersAsync` | `schema_name`, `table_name`, `trigger_name`, `is_disabled`, `is_instead_of_trigger`, `definition` |
| `IndexesAsync` | `schema_name`, `table_name`, `index_name`, `index_type`, `is_unique`, `is_primary_key`, `is_unique_constraint`, `has_filter`, `filter_definition`, `is_disabled` |
| `IndexColumnsAsync` | `schema_name`, `table_name`, `index_name`, `column_name`, `expression`, `ordinal_position`, `key_ordinal`, `is_descending`, `is_included` |
| `ForeignKeysAsync` | `constraint_name`, `schema_name`, `table_name`, `column_name`, `referenced_schema`, `referenced_table`, `referenced_column`, `ordinal_position`, `on_update`, `on_delete`, `is_disabled` |

Definitions and visibility depend on server permissions. Index columns can include computed expressions, non-key columns and internal entries whose column name is null.

## Planning a migration

Inspect schemas and views, then collect each table's indexes, index columns, foreign keys and triggers. Preserve column order, expressions, predicates, included columns, referential actions and provider-specific options when deciding what the destination can represent. For SQLite, use table options and the foreign-key check to identify relevant storage choices and existing violations. Check each definition and provider-specific value against the types and features supported by the destination.

Each enumeration opens a live connection. Separate catalog calls are not a single consistent snapshot, and concurrent DDL or permissions can change what they show. Arrange a provider-appropriate consistent inspection when necessary, and validate the resulting migration plan against the source and destination. Schema changes and data transfer require separate operations.
