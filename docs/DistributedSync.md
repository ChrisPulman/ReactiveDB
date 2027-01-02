# Offline application synchronization

Version 0.1.0-beta.1 is a prerelease for evaluation. It is not a stable release and does not promise production readiness.

```shell
dotnet add package ReactiveDB.Sync --prerelease
```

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

For network exchange, each host serves its store and each peer pulls from the
other one. The host supplies the certificate authorization callback, the
transport listener and the links:

```csharp
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;
using ReactiveDB.Sync;

namespace Examples;

public static class NetworkSync
{
    public static Task ServeAsync(
        SyncStore local,
        Stream connection,
        X509Certificate2 certificate,
        X509Certificate2Collection roots,
        Func<string, string, CancellationToken, ValueTask<bool>> authorize,
        CancellationToken cancellationToken) =>
        local.CreatePagedServer("sync", authorize).ServeAsync(connection, certificate, roots, cancellationToken);

    public static Task PullAsync(
        SyncStore local,
        ReconnectingDatabaseLink remoteLink,
        CancellationToken cancellationToken) =>
        local.PullAsync(remoteLink, "sync", cancellationToken);
}
```

`remoteLink` may be a `DatabaseLinkClient` or `ReconnectingDatabaseLink`. Run
one pull in each direction for two-way exchange. Pull cancellation stops that
pump; the host owns link disposal and restart policy. Stop all sessions of a
server before you dispose its store.

## Paged transfer

The paged endpoint transfers at most 1,024 changes per page. There is no
limit on the number of pages. The store never compacts its history. Old
values and deletion records remain on disk, so allow space for every edit.
The V1 protocol is unchanged. The endpoint checks permission for each request
and subscription update. It passes the base name (`sync` here) to `authorize`.

For a paged `SyncLinkServer` over TLS TCP, TLS authentication has a 15-second
limit. After TLS succeeds, a fresh 15-second limit applies to the complete
reactive V1 capability request. Both limits are removed after successful setup.

| Operation | Answer |
| --- | --- |
| `sync.positions` | Subscription with the largest sequence that the peer holds of each replica. |
| `sync.page.<replica>.<sequence>` | The next changes of one replica after this sequence, in order. |
| `sync` | The complete history in one response, including for peers that use `WatchQueryAsync("sync")`. |

The base name can have 70 characters. After a disconnect the reconnecting link
delivers fresh positions, and the pull continues after the last imported page.
Each page is one atomic import.

The position of a replica is the last sequence before the first gap, not the
largest one. Changes of a third replica can arrive in any order, for example
through `ApplyAsync`. A store that holds sequence 3 but not 1 and 2 has the
position 0 and requests them again when a peer has them. With the largest
sequence as position they would be missing forever. A gap that no peer can fill
only makes a pull read the changes after it again.

If the changes of one replica are refused, the pull imports the changes of all
other replicas first and then fails.

Each response allows **1,048,000 bytes** of UTF-8 JSON, including brackets,
commas and escaping. The limit is inclusive.

- A page ends before the first change that would exceed either limit. One
  change must fit by itself in a page (about 1 MB). Otherwise the request for
  that change fails. Earlier pages stay imported.
- The complete history must fit both the 1,024-change and byte limits.
  Its rows contain escaped JSON strings in the `payload` column, so they can
  take more space than the same changes in a page. If either limit is exceeded,
  the request or subscription fails. No partial history is returned. Use
  the paged pull to continue.
- All replica positions must fit in one response. The number that fits
  depends on the sequence lengths. An oversized positions subscription fails.

WebSocket hosts serve the same pages. Pass an accepted and authenticated socket to
the server, whose `authorize` callback then receives the name of the principal
instead of a certificate fingerprint. The peer pulls as above, with a link from
`ConnectWebSocketAsync`:

```csharp
using System.Net.WebSockets;
using System.Security.Claims;
using ReactiveDB.Sync;

namespace Examples;

public static class WebSocketSync
{
    public static Task ServeAsync(
        SyncLinkServer server,
        WebSocket socket,
        ClaimsPrincipal authenticatedUser,
        CancellationToken cancellationToken) =>
        server.ServeWebSocketAsync(socket, authenticatedUser, cancellationToken);
}
```

The HTTP host must require HTTPS, authenticate the request and check a browser
Origin before it accepts the upgrade. See [WebSocket links](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/WebSocketLinks.md).

## Clock limit

A remote change is refused with `ArgumentException` when its clock is larger than
2^52 plus 2^20 for each second since 1970-01-01 UTC. Otherwise one change with the
largest clock would make every later local edit overflow.

Correct replicas cannot diverge because of this rule. An edit advances the
largest known clock by one, so a correct clock never exceeds the number of all
edits. Replicas would need one million edits each second for 142 years to reach
the smallest limit, which also applies to a computer without a set wall clock.
If an incorrect replica sends a clock just below the limit, the limit grows
faster than replicas can edit. A replica whose wall clock is behind can refuse
such changes at first, and accepts the same changes when its clock has advanced.
Changes that a store already holds are never refused.

A file from an earlier version can already contain an unreasonable clock. It
opens unchanged and can be exported. `SetAsync` then throws `OverflowException`,
because peers would refuse the edit. To repair it, open a new file with a new
replica identity and import `Export()` without the changes above the limit.

V1 retains all changes and tombstones indefinitely. There is no automatic
history compaction, deletion garbage collection, vector-clock causality, custom
conflict resolver, peer discovery, or background scheduler. Remote changes are
trusted application data: authentication and authorization must restrict which
replicas can supply changes. Protect the local file as application data.

The store reads the complete history once after it was opened, and not again for
each edit or page. The history is held in memory.

## Limit of complete snapshots, and recovery

`CreateServer("sync", authorize)` and `PullAsync(link.WatchQueryAsync("sync", token), token)`
still transfer the complete history as one snapshot. Repeated snapshots and
restarted database versions are safe because reconciliation uses immutable
change identities.

The snapshot limit counts immutable changes, including repeated edits to
one key and tombstones, rather than the number of keys in `Snapshot()`. A
1,024-change history fits the row limit when its payload also fits the message
limits. The 1,025th retained change makes this transport fail the subscription
with `InvalidOperationException`; it does not truncate the history or acknowledge
a partial import. The source keeps its committed changes, and the destination
keeps its last successfully imported snapshot. Reopening either file preserves
those histories. An application can exchange explicit batches through `Export()`
and `ApplyAsync()` beyond this transport boundary, or use the paged transfer.

`SyncStoreTests.SustainedHistoriesConvergeAfterRestart` covers 1,023, 1,024 and
1,025 changes delivered in reversed batches with duplicate retries, an early
tombstone and journal recovery. `ConflictingIdentityAndRefusedClockPreserveHistory`
checks atomic rejection of conflicting identities and of an unreasonable clock
within one batch. `DatabaseLinkSyncTests.SnapshotLimitPreservesAcknowledgedChanges`
exercises the authenticated link below, at and above its row limit, then reopens
both peers and completes the remaining import directly.
`PullFailuresPreserveAcknowledgedHistory` also checks malformed snapshots,
stream failure after an acknowledged import, cancellation and continued use.
`SyncConvergenceTests` lets three replicas converge after random edits, gaps,
short pages, interruptions and restarts.
`SyncLinkServerTests.OfflineReplicasExchangeLongHistories` exchanges 1,100
offline edits of each side over authenticated links, and
`WebSocketHostServesLongHistories` pulls more than 1,100 changes over `wss`. These are correctness
cases, not a measurement of production throughput.
