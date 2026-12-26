# Atomic SQL scripts

`ExecuteBatchAsync` extends `Database` and `DatabaseFile`. All DDL and DML statements execute in one transaction. It returns the total affected row count. Errors and cancellation discard all staged changes.

An optional `BEGIN`, `BEGIN TRANSACTION`, or `START TRANSACTION` must be the first statement and must end with `COMMIT`, `ROLLBACK`, or `ABORT`. Keywords are case-insensitive, and whitespace or comments may separate them. `ROLLBACK` and `ABORT` both return zero and leave the snapshot unchanged. Nested, standalone, and malformed transaction controls are rejected before execution. The frame applies only to one batch; it does not open a session transaction.

Inside that frame, `SAVEPOINT name` records the current staged state. `ROLLBACK TO SAVEPOINT name` restores the saved writes, sequence values and affected row count; it discards younger savepoints but retains the named one. `RELEASE SAVEPOINT name` discards the named and younger savepoints without undoing writes. The `SAVEPOINT` keyword is optional after `ROLLBACK TO` and `RELEASE`. If a name is reused, the newest live match wins. An unknown name fails the entire batch, just like any other statement error.

Semicolons inside single quoted literals or double quoted identifiers are preserved. Doubled quotes are escaped. Line comments and nested block comments are removed before execution. Unterminated quotes and block comments are rejected. Nested transactions are unsupported.

## Connection scripts

Call `DatabaseConnection.ExecuteScriptAsync(sql, cancellationToken)` for ordered results. The connection checks the script before it starts, then resolves catalog objects and prepared names in execution order. Each query or `RETURNING` projection contributes one `SqlScriptResult`, even when its row set is empty. `StatementOrdinal` counts all nonempty statements from one. `Rows` is materialized before the next statement starts. Empty statements, controls and ordinary commands contribute no result. Failure throws with the statement location available through `SqlDiagnostic.Get`.

Outside an explicit transaction each successful mutation commits separately. A later execution error stops the script and leaves earlier commits in place. Use the atomic database API above when all writes must publish together.

## Connection transactions

Open a transaction with `ExecuteSqlAsync("BEGIN", token)` or a script. The frame survives the end of a call. The same connection's `QuerySql`, `ExecuteSqlAsync`, `ExecuteReturningAsync` and `ExecuteScriptAsync` see the staged catalog. Other connections see committed versions. A successful `COMMIT` publishes once. `ROLLBACK` and `ABORT` discard the entire frame. All three return to autocommit. `InTransaction` remains true while the frame is active or awaiting rollback.

| Event | Effect |
| --- | --- |
| Nested opener, invalid control, missing savepoint, syntax or binding error before execution | The existing frame stays unchanged. A closer without a frame fails in autocommit. |
| Cancellation before a command starts | No effect on the frame. |
| Constraint failure or cancellation during a mutation, or failure while consuming staged query rows | Ordinary work and commit are blocked. Use full rollback or restore a live savepoint. |
| `ROLLBACK TO` | Restores staged data and sequences, removes younger captures, retains the named capture and permits work again. |
| `RELEASE` | Removes the named capture and younger captures. Changes remain staged. |
| Failed commit, including a competing publication | Only full rollback or disposal can clear the failed frame. A file durability failure after replacement may require reopening to establish the outcome. |
| Connection disposal | Drops pending work and closes owned attachments. The primary database remains caller-owned. Reopening starts without a frame. |

Explicit frames use the primary database with the default catalog selection. Attached writes, attachment changes and catalog selection changes cannot join a frame. Complete each operation before starting the next. Prepared statements and variables retain their existing handle lifetime and are outside data savepoints. No new catalog or journal format is required.

Outside a transaction, a write or script waits for the running one on the same connection. Inside a transaction, an overlapping call fails with `InvalidOperationException`.
