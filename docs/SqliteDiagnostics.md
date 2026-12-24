# SQLite live diagnostics

The optional `ReactiveDB.Sqlite` package exposes diagnostic queries through `SqliteLive`. Supply a `RelationalDatabase` connected to your SQLite provider, for example one created with `SqliteLive.Connect(connectionFactory)`. The adapter does not install or select a provider for you. These diagnostics execute SQLite PRAGMA statements rather than table-valued PRAGMA functions.

Each method returns an asynchronous stream of case-insensitive row dictionaries. Constructing a stream validates its arguments. Enumerating it opens the operation's connection and executes the query. Consume or dispose the enumerator to release that connection, and pass your cancellation token to the call and enumeration as appropriate. Provider errors can arrive during enumeration.

## Check database integrity

Use `SqliteLive.QuickCheckAsync(database, "main", 100, token)` for SQLite's faster structural check. Use `SqliteLive.IntegrityCheckAsync(database, "main", 100, token)` for the more extensive check. Both return a `message` column. A successful clean check returns `"ok"`. Otherwise, inspect all returned diagnostic messages. The positive `maximumErrors` argument caps reported errors and is not a row-scan budget or execution timeout. The adapter quotes the validated schema identifier and formats the validated positive integer limit as an invariant SQL literal because these PRAGMA arguments cannot be bound through the provider.

Integrity checks can perform substantial reads and consume CPU on large databases. Quick checks perform fewer consistency checks and do not offer the same coverage. These methods report findings without repairing the database. Foreign-key consistency is checked separately with `SqliteLive.CheckForeignKeysAsync(database, tableName, schema, token)`.

## Inspect storage counters

Call `SqliteLive.StorageAsync(database, "main", token)` to obtain one row containing `page_size`, `page_count`, `free_pages`, `schema_version`, `user_version`, and `application_id`. The adapter issues one command containing six schema-qualified PRAGMA statements and consumes one result set per statement through `NextResultAsync`. Your provider must support multiple statements and advancing between their result sets. The schema identifier is quoted by the adapter.

Values are 64-bit integers. A missing result set, empty result or database null raises `InvalidDataException`. `free_pages` counts pages on the SQLite freelist. Check filesystem capacity separately. Page counters describe the selected SQLite database and should not be treated as a complete measure of WAL, journal, or filesystem storage. Combining the six statements into one command does not make them a single atomic SQLite snapshot.

## Inspect a live scan plan

Pass the same `RelationalScan` options used by your application to `SqliteLive.ExplainScanAsync(database, "telemetry", "main", options, token)`. This constructs the live scan SQL and runs `EXPLAIN QUERY PLAN`, returning SQLite's `id`, `parent`, `notused`, and `detail` columns. It does not enumerate the scan's application rows. Plan preparation can still access schema information and incur connection and provider costs.

The plan describes the selected database's current schema, indexes, statistics, and bound scan values. SQLite can change plan text and choices between engine versions. Avoid treating `detail` text as a stable machine-readable contract or using a plan as a substitute for measuring the actual workload.

## Schema, consistency, and failures

Use an explicit schema such as `"main"`. Attached databases and temporary objects belong to a connection. Because a live operation obtains a connection from your factory, an attachment or temporary object created on another connection might not exist there. Configure each connection consistently when diagnostics depend on those objects.

Separate calls are separate operations and do not provide one shared diagnostic snapshot. Concurrent writes, schema changes, and different connection settings can affect their results. The provider and SQLite determine locking, busy handling, cancellation responsiveness, and transaction visibility.

Null database arguments, invalid schema or table identifiers, invalid scan options, and nonpositive error limits are rejected before query execution. Unsupported engine features, missing schemas or tables, permissions, locks, and I/O problems are surfaced through the provider. Cancellation is forwarded to the relational operation. It does not guarantee immediate interruption of native SQLite work. Preserve diagnostic messages and provider exceptions when investigating a failure.
