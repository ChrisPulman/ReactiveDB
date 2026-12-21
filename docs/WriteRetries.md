# Retrying database writes

`Database.WriteWithRetryAsync` and `DatabaseFile.WriteWithRetryAsync` replay a write callback when its outer transaction loses publication to a concurrent commit. Each attempt starts from a fresh database snapshot and receives a new `DatabaseTransaction` and `DatabaseWriteAttempt`. A successful call returns the committed version as `long`.

```csharp
using ReactiveDB;

var database = new Database();
var readings = new TableDefinition<long, (long Id, double Value)>(
    "readings", static row => row.Id);
var cancellationToken = CancellationToken.None;

_ = await database.WriteAsync((transaction, token) =>
{
    token.ThrowIfCancellationRequested();
    _ = transaction.Create(readings);
    return ValueTask.CompletedTask;
}, cancellationToken);

var options = new DatabaseWriteRetryOptions(
    maximumAttempts: 3,
    delay: TimeSpan.FromMilliseconds(10),
    timeout: TimeSpan.FromSeconds(5));

try
{
    long version = await database.WriteWithRetryAsync(
        async (transaction, attempt, token) =>
        {
            _ = await transaction.Open(readings).InsertAsync([(1L, 42.5)], token);
        },
        options,
        cancellationToken);
    Console.WriteLine($"Committed version {version}");
}
catch (DatabaseWriteConflictException conflict)
{
    Console.WriteLine($"Attempt {conflict.Attempt.Number} conflicted with version {conflict.LatestVersion}");
}
```

The same callback and options apply to `DatabaseFile`. Open a file with its registered schema as usual and keep the handle open until the operation completes. File writes use the existing durable publication path and its guarantees described in [durability](durability.md).

## Limits and cancellation

`maximumAttempts` is the total number of attempts including the first, from 1 through 1024. `delay` is the fixed delay between attempts, from zero through one day. `timeout` is a positive duration up to one day for the entire operation. Invalid options are rejected by the constructor.

The caller's cancellation token and the timeout both cancel cooperatively. Pass the callback token to operations and check it during other work. A callback that ignores cancellation can delay completion beyond the timeout. Cancellation is not a guarantee that an external action performed by a callback can be undone.

## Replay and conflict handling

Only an outer stale publication conflict is retried. Each retry re-executes the full callback from a new snapshot, so reads and decisions inside it can change. Constraint violations, callback errors, nested conflicts and storage errors are not retry signals and propagate to the caller. If the attempt limit is exhausted, `DatabaseWriteConflictException` exposes the final `Attempt` and the `LatestVersion` observed at the conflict.

The attempt metadata includes the one-based `Number`, its snapshot `BaseVersion`, a fresh `AttemptId` GUID and a `DatabaseId` GUID scoped to the database handle. These values help correlate attempts. The attempt ID changes on replay and is not a stable idempotency key for the whole operation.

Keep the callback safe to run more than once. Stage database changes inside the transaction and perform external effects only after the call succeeds, or use application-owned idempotency and reconciliation for effects that must occur during an attempt. A write error with an uncertain durable outcome needs reconciliation before resubmission. Retrying a conflict does not turn a duplicate key or other invalid operation into a valid write.
