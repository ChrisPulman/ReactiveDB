# Offline application synchronization

`ReactiveDB.Sync` is an optional application-level synchronization package. It
stores immutable key/value changes in a dedicated `.dbrx` file. The core storage
engine does not automatically replicate arbitrary SQL transactions or tables.

```csharp
using ReactiveDB.Sync;

namespace Examples;

public static class OfflineSync
{
    public static async Task ExchangeAsync(CancellationToken cancellationToken)
    {
        var leftId = Guid.Parse("a3e04b6f-74ca-4b6f-8fa5-3e8e213a5c40");
        var rightId = Guid.Parse("d9f42c19-4a8c-41a5-9cf8-0d9e7347b621");
        await using var left = await SyncStore.OpenAsync("left.dbrx", leftId, cancellationToken);
        await using var right = await SyncStore.OpenAsync("right.dbrx", rightId, cancellationToken);

        _ = await left.SetAsync("customer/42", "application JSON or another opaque string", cancellationToken);
        _ = await left.SetAsync("customer/obsolete", null, cancellationToken); // durable tombstone
        _ = await right.ApplyAsync(left.Export(), cancellationToken);
        _ = await left.ApplyAsync(right.Export(), cancellationToken);

        foreach (var change in left.Snapshot().Values.Where(static change => !change.Deleted))
        {
            Console.WriteLine($"{change.Key}: {change.Value}");
        }
    }
}
```

Persist one unique nonempty replica GUID for each file. Reopening with another
identity fails. Never clone a file and write both copies using the same identity:
origin sequence numbers must have one writer. All mutations go through
`SyncStore`; the underlying file is owned by the store.

`Export()` returns a consistent complete retained change set. `ApplyAsync()`
atomically imports a complete or incremental batch, ignores exact duplicates,
and rejects reused change identities with different content. Validation failure
leaves the entire batch uncommitted. Local edits and imports serialize within
each store. Acknowledged changes use the existing `.dbrx` durable commit path and
recover after reopening.

`Snapshot()` returns the winning change for each ordinal application key,
including deletions. Conflicts use the greatest Lamport clock, followed by the
greatest ordinal normalized replica GUID, followed by origin sequence. This
policy is deterministic and independent of delivery order or wall clock. A local
edit advances beyond every observed timestamp. Concurrent losing changes remain
retained for deduplication and reconciliation. Filter `Deleted` entries when
presenting application data. Applying values into a separate application
database is a host responsibility and has no cross-file transaction guarantee.

For network exchange, each host serves an authenticated existing database link
using the endpoint returned by `store.CreateServer("sync", authorize)`. The host
supplies the certificate authorization callback and transport listener. Each
peer pulls the other's allowlisted snapshot operation:

```csharp
using ReactiveDB;
using ReactiveDB.Sync;

namespace Examples;

public static class NetworkSync
{
    public static Task PullAsync(
        SyncStore local,
        ReconnectingDatabaseLink remoteLink,
        CancellationToken cancellationToken) =>
        local.PullAsync(remoteLink.WatchQueryAsync("sync", cancellationToken), cancellationToken);
}
```

`remoteLink` may be a `DatabaseLinkClient` or `ReconnectingDatabaseLink`. Run
one pull in each direction for two-way exchange. The reconnecting link sends a
fresh complete query snapshot after reconnect. Coalescing intermediate
snapshots, repeated snapshots, and restarted database versions are safe because
reconciliation uses immutable change identities rather than transport versions.
Commands are not replayed. Pull cancellation stops that pump; the host owns link
disposal and restart policy.

V1 retains all changes and tombstones indefinitely. There is no automatic
history compaction, deletion garbage collection, vector-clock causality, custom
conflict resolver, peer discovery, or background scheduler. The existing link's
materialized-query row and message-size limits apply (including its 1,024-row
bound); a complete change set must fit those limits for this snapshot transport.
Direct batch exchange is independent of the link bound. Partitioned/paged
anti-entropy is future work. Remote changes are trusted application data:
authentication and authorization must restrict which replicas can supply
changes. Protect the local file as application data.

## Retained-history boundary and recovery

The network snapshot limit counts immutable changes, including repeated edits to
one key and tombstones, rather than the number of keys in `Snapshot()`. A
1,024-change history fits the row limit when its payload also fits the message
limits. The 1,025th retained change makes this transport fail the subscription
with `InvalidOperationException`; it does not truncate the history or acknowledge
a partial import. The source keeps its committed changes, and the destination
keeps its last successfully imported snapshot. Reopening either file preserves
those histories. An application can exchange explicit batches through `Export()`
and `ApplyAsync()` beyond this transport boundary; automatic paged network
reconciliation remains future work.

`SyncStoreTests.SustainedHistoriesConvergeAfterRestart` covers 1,023, 1,024 and
1,025 changes delivered in reversed batches with duplicate retries, an early
tombstone and journal recovery. `ConflictingIdentityAndClockOverflowPreserveHistory`
checks atomic rejection of conflicting identities within one batch and clock
exhaustion across restart. Clock exhaustion raises `OverflowException` without
committing another change. `DatabaseLinkSyncTests.SnapshotLimitPreservesAcknowledgedChanges`
exercises the authenticated link below, at and above its row limit, then reopens
both peers and completes the remaining import directly.
`PullFailuresPreserveAcknowledgedHistory` also checks malformed snapshots,
stream failure after an acknowledged import, cancellation and continued use.
These are bounded-history correctness cases, not production throughput or
unbounded anti-entropy qualification.
