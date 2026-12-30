# SQL write queue

Share one `SqlWriteQueue` around a `Database` or `DatabaseFile` to serialize writes. Capacity bounds waiting commands. Admission waits asynchronously when the queue is full. Commands run once in admission order, and an error affects only the command that raised it. Route all writers through the same queue when commit order matters.

Each command captures the caller’s execution context before waiting for capacity. For example, a write awaited inside an `await foreach` over `db.Current.QuerySql(...)` shares the reader’s [memory lease](PagedDatabase.md) even when SQL logging is enabled. The worker restores its own context after starting the executor. A caller that suppresses execution context flow passes no ambient values, including the lease.

A write can still wait behind an earlier command from a different caller that needs the reader’s memory. Close the cursor before waiting in that situation, or give the blocking command a cancellation deadline.

Cancellation stops admission, prevents a pending command from starting, and passes through to a running executor. `DisposeAsync` closes admission and waits for accepted commands to drain. It does not cancel them. Cancel any blocked command through its own token before awaiting disposal. The caller retains ownership of the database.
