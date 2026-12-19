# Atomic SQL scripts

`ExecuteBatchAsync` extends `Database` and `DatabaseFile`. All DDL and DML statements execute in one transaction. It returns the total affected row count. Errors and cancellation discard all staged changes.

An optional `BEGIN`, `BEGIN TRANSACTION`, or `START TRANSACTION` must be the first statement and must end with `COMMIT`, `ROLLBACK`, or `ABORT`. Keywords are case-insensitive, and whitespace or comments may separate them. `ROLLBACK` and `ABORT` both return zero and leave the snapshot unchanged. Nested, standalone, and malformed transaction controls are rejected before execution. The frame applies only to one batch; it does not open a session transaction.

Inside that frame, `SAVEPOINT name` records the current staged state. `ROLLBACK TO SAVEPOINT name` restores the saved writes, sequence values and affected row count; it discards younger savepoints but retains the named one. `RELEASE SAVEPOINT name` discards the named and younger savepoints without undoing writes. The `SAVEPOINT` keyword is optional after `ROLLBACK TO` and `RELEASE`. If a name is reused, the newest live match wins. An unknown name fails the entire batch, just like any other statement error.

Semicolons inside single quoted literals or double quoted identifiers are preserved. Doubled quotes are escaped. Line comments and nested block comments are removed before execution. Unterminated quotes and block comments are rejected. Nested transactions are unsupported.
