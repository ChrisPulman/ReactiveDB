# SQL write queue

Share one SqlWriteQueue around a Database or DatabaseFile to serialize its writers. Capacity bounds waiting commands; admission waits asynchronously when full. Commands run once in admission order, and errors affect only their own result. Cancellation is checked before execution. DisposeAsync stops admission and drains accepted commands. The caller retains ownership of the underlying database. Avoid independent writers when serialized commits are required.

Each command runs in the execution context of the call to `ExecuteSqlAsync`. For example, a queued update inside an `await foreach` loop can share the open result's [memory lease](PagedDatabase.md#one-budget-for-statements-subscriptions-and-page-caches). This also works with SQL logging enabled. Creating the queue inside a loop does not give later writers access to that reader's lease.

Suppressing execution context flow makes the write independent. If it needs a lease held by the reader, close the reader before awaiting the write. The same applies when an earlier independent writer is already waiting for that lease. The queue preserves admission order. Disposing the queue waits for accepted writes, so release the reader or cancel the blocked command with its own token before awaiting disposal.
