# ReactiveDB shell and diagnostics

Run `ReactiveDB.Shell -no-init -csv -header :memory: "SELECT 1 AS value"` to print a CSV header and one record.
Supply a database path in place of `:memory:` for a durable session. Without a SQL argument the shell reads
semicolon-terminated statements and line-oriented dot commands. Use `-help` for switches and `.help` for commands.
The default initialization script is `.reactivedbrc` in the user's home directory. Choose another with
`-init FILE` or disable initialization with `-no-init`. Only load scripts you trust. They can open and write files.

## Scripts and output

Use single or double quotes around dot-command arguments and double the matching quote to escape it.
Backslashes are literal. A pending SQL statement takes precedence over dot commands. Nested `.read` files
use absolute normalized paths for cycle detection and have a depth limit of 16. Relative filenames resolve
from the process working directory. Patterns are case-sensitive literal substrings. No OS command is enabled.

Results go to standard output. Errors, timing, prompts and input echo go to standard error. Echo repeats
the supplied input verbatim, so keep it disabled for sensitive scripts. Use `-bail` to stop at the first error.
Invocation errors return 2, execution errors return 1 and batch interruption returns 130.

`.output FILE` changes the normal result destination. `.once FILE` affects the next result only.
A SQL failure before a result is available leaves the target pending. Starting a result consumes the
target even if opening or writing it fails. Use `stdout` to route back to the original result stream.
For example, the first result below goes to the file and the second goes to the normal stream.

```text
.mode json
.once result.json
SELECT 1 AS first;
SELECT 2 AS second;
```

Use `.import --csv --header --append data.csv items` to append by column name.
For creation supply `--create --schema 'id INTEGER PRIMARY KEY, label VARCHAR'` instead of `--append`.
Without a reject allowance a failure rolls back the import, including table creation. The message has the number of
records read up to the failure, including the header and skipped records. JSON arrays use
`--json` and are read as a whole. Use `--jsonlines` to read a sequence of objects one line at a time.
Use `.backup FILE` for a committed snapshot. To examine a backup, open a memory session, run
`.restore FILE`, then use `.backup` to save the restored state before exiting.
`.backup` never replaces an existing file.

The shell exports query results as CSV or JSON with `.mode` and `.once`.

## File transfer

`COPY`, `EXPORT DATABASE` and `IMPORT DATABASE` are refused by default. To allow them in one existing folder, start
the shell with `-allow-files FOLDER`:

```text
ReactiveDB.Shell -no-init -allow-files transfer shop.dbrx "COPY items TO 'items.parquet'"
ReactiveDB.Shell -no-init -allow-files transfer shop.dbrx "EXPORT DATABASE 'exported' (FORMAT parquet)"
ReactiveDB.Shell -no-init -allow-files transfer copy.dbrx "IMPORT DATABASE 'exported'"
```

- SQL paths are relative to the folder, not to the working directory. The folder itself can be relative to the working
  directory. The shell resolves it once at the start.
- The [path rules of SQL transfer](sql-copy.md#paths) apply. A path that leaves the folder with `..` or an absolute path
  is refused, and so is a path through a symbolic link or junction. Letter case must match in absolute paths, also on
  Windows. A folder that is itself a link refuses every transfer.
- The folder stays allowed after `.open` and `.restore`. SQL cannot change it. A `-readonly` session refuses all transfers.
- The option can be used once. A missing folder or a file-system root such as `C:\` ends the shell with exit code 2.
- The option limits only SQL statements. Dot commands such as `.once`, `.import` and `.backup` use any path that you type.

The [shell drill](shell-drill.md) shows each step with its result.

## Diagnostic log

The log belongs to the database handle and starts disabled on every open. To collect query events, run

```sql
SET logging_capacity = 256;
SET logging_component = 'query';
SET enable_logging = true;
SELECT current_query_id() AS query_id;
SELECT * FROM reactivedb_logs();
SELECT * FROM reactivedb_log_status();
RESET enable_logging;
```

Capacity is 1 through 65,536 events. The oldest event is evicted first, including when reducing capacity.
The status row reports retained and dropped events and counts sink failures independently. Reading either
log relation does not publish another event. Disabling collection retains the current snapshot.
Events use UTC timestamps, fixed labels and numeric measurements. No SQL, argument values, URLs, rows,
exception text or provider payloads are copied into the log. Elapsed ticks use a monotonic clock.
Allocated bytes measure process-wide allocation changes and may include concurrent work. Peak reserved
bytes and spill bytes use the statement's resource account when one is active.

Each event has a query, a context and a session identity. All statements of one transaction share the context
identity, and each statement has its own query identity. These labels describe the end of an operation:

| Component | Label | Severity | Meaning |
| --- | --- | --- | --- |
| `query`, `transaction` | `failed` | `error` | The statement raised an error |
| `query`, `transaction` | `cancelled` | `error` | The caller's token stopped the statement, also when the caller set a deadline on it |
| `query`, `transaction` | `timeout` | `error` | The statement raised `TimeoutException`, or the deadline of `WriteWithRetryAsync` ended |
| `transaction` | `statement` | `info` | A statement completed inside its transaction |
| `transaction` | `rollback` | `info` | The transaction was abandoned |
| `transaction` | `commit` | `debug` | The transaction was published |
| `storage` | `checkpoint` | `info` | A checkpoint was published |
| `storage` | `shutdown` | `info` | The database file was closed. A log without it ended abruptly |

Use `logging_level` with `debug`, `info` (default) or `error`. Components are `all` (default),
`query`, `transaction` and `storage`. A transaction statement event records execution, not a commit.
The default `logging_storage` is `memory`. Both `stderr` and `file` also retain the bounded memory history.
For file logging the host must first call `database.Current.SetLogDirectory(directory)` with a trusted
dedicated directory. SQL cannot grant that access. The active file is `reactive.log`, with up to three
numbered archives and 1 MiB per file. Set `logging_flush` to true to request a durable file flush or
explicitly flush standard error for each event.

## Diagnostic bundle

Write one JSON file for a support request:

```text
ReactiveDB.Shell -no-init -diagnostics bundle.json data.dbrx
```

In an open session use `.diagnostics bundle.json`, which also includes the events that the session collected.
The option runs an optional SQL argument first and does not read standard input. An existing file is never replaced.

The bundle has the engine build, the runtime, the number of tables, views, columns, constraints and indexes, storage
counters, settings, log counters and log events. It is built from a fixed list of fields and has no statement text, object
name, path, row value or exception text. A setting that can hold a name or a path reports only whether it changed.

Environment reads are denied by default. Grant an individual allowlisted variable with `-allow-env NAME`.
External resource providers and irreversible teardown approval are registered by the host through
`ExternalResourceRegistry`. Its bindings are process-local. Deregistration leaves the resource alive.
Inspect `GetPendingCleanup()` after failed publication or teardown and retry with the same owned handle.
