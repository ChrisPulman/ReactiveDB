# Atomic SQL scripts

ExecuteBatchAsync extends Database and DatabaseFile. All DDL and DML statements execute in one transaction. It returns total affected rows. Errors and cancellation discard all staged changes. Optional BEGIN or BEGIN TRANSACTION framing requires a final COMMIT or ROLLBACK; rollback returns zero and leaves the snapshot unchanged.

Semicolons inside single quoted literals or double quoted identifiers are preserved. Doubled quotes are escaped. Line and block comments are removed before execution. Unterminated quotes and block comments are rejected. Nested transactions are unsupported.
