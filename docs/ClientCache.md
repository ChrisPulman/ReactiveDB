# Desktop file-search caches

A desktop file-search client built with Native AOT can keep its search index in packed pages and persist one typed row per page. Use `(root, page number)` as the key and a separate header row per root containing the generation and page count. Publish changed pages and the header in the same `DatabaseFile.WriteAsync` callback. A reader captures one `DatabaseSnapshot` and reads both tables from it, so it sees a complete committed generation.

## Store pages and a header atomically

This example uses source-generated JSON metadata and explicit key selectors. It needs no reflection. The caller owns the packed page format. The database stores each page as an opaque byte array. With this JSON codec, `byte[]` is serialized as Base64. Splitting the rows reduces the journal payload for a small update. The catalog still resides in memory.

```csharp
using ReactiveDB;
using System.Text.Json.Serialization;

var token = CancellationToken.None;
var pages = new TableDefinition<(string Root, int Number), CachePage>(
    "cache_pages", static row => (row.Root, row.Number));
var headers = new TableDefinition<string, CacheHeader>(
    "cache_headers", static row => row.Root);
var schema = new DatabaseSchema()
    .Register(pages, CacheJson.Default.CachePageArray)
    .Register(headers, CacheJson.Default.CacheHeaderArray);
await using var file = await DatabaseFile.OpenAsync("search-cache.dbrx", schema, token);

if (file.Current.Version == 0)
{
    await file.WriteAsync((tx, ct) =>
    {
        _ = tx.Create(pages);
        _ = tx.Create(headers);
        return ValueTask.CompletedTask;
    }, token);
}

const string root = "root-1";
// Pack and copy application buffers before starting the transaction.
CachePage[] refresh =
[
    new(root, 0, new byte[] { 1, 2, 3 }),
    new(root, 1, new byte[] { 4, 5, 6 }),
];
await file.WriteAsync(async (tx, ct) =>
{
    var pageTable = tx.Open(pages);
    await pageTable.DeleteAsync(row => row.Root == root, ct);
    await pageTable.UpsertAsync(refresh, ct);
    await tx.Open(headers).UpsertAsync([new(root, 1, refresh.Length)], ct);
}, token);

// Replace one page without serializing the unchanged page into this commit.
var changed = new CachePage(root, 1, new byte[] { 7, 8, 9 });
await file.WriteAsync(async (tx, ct) =>
{
    var header = tx.Open(headers).Current.Rows[root];
    await tx.Open(pages).UpsertAsync([changed], ct);
    await tx.Open(headers).UpsertAsync(
        [header with { Generation = checked(header.Generation + 1) }], ct);
}, token);

// Every yielded snapshot contains a consistent header and set of pages.
await foreach (var snapshot in file.WatchAsync(token))
{
    var header = snapshot.Open(headers).Current.Rows[root];
    var rows = snapshot.Open(pages).Current.Rows;
    for (var number = 0; number < header.PageCount; number++)
    {
        var page = rows[(root, number)];
        Console.WriteLine($"Generation {header.Generation}, page {number}: {page.Bytes.Length} bytes");
    }

    break; // A desktop refresh loop normally continues until cancellation.
}

internal sealed record CachePage(string Root, int Number, byte[] Bytes);
internal sealed record CacheHeader(string Root, long Generation, int PageCount);

[JsonSerializable(typeof(CachePage[]))]
[JsonSerializable(typeof(CacheHeader[]))]
internal sealed partial class CacheJson : JsonSerializerContext;
```

The full refresh deletes stale rows for that root and inserts contiguous page numbers starting at zero. Validate page count, page sizes and packed contents before publication. For a partial update, preserve unchanged rows and update the header in the same callback. Derive the next generation from the transaction's header. The generation is an application marker, separate from the database-wide `snapshot.Version`. A competing transaction can cause `WriteAsync` to throw `InvalidOperationException`. Serialize cache writers or use the explicit [write retry API](WriteRetries.md) with a callback safe to run again.

Treat stored rows and their byte arrays as immutable. The immutable index does not freeze mutable objects inside a row. Copy caller-owned or pooled buffers before storing them, and keep them alive unchanged for every snapshot that can reference them. Never return a stored array to a pool. A copy is unnecessary only when the application transfers exclusive ownership and can enforce this lifetime.

## Read and observe committed versions

Capture `var snapshot = file.Current` once for a one-shot read, then open both tables from that snapshot as above. Re-reading `file.Current` between the header and pages can cross a commit boundary. Table enumeration has no page-order guarantee. Use the header count and explicit numeric lookups, or sort by page number. Do not mix independently captured table snapshots.

`file.WatchAsync(cancellationToken)` yields the current snapshot when enumeration starts, then later committed snapshots. Notifications follow successful publication. A slow consumer may skip intermediate versions and receive the latest committed snapshot. Use this API to refresh state. Keep a separate durable log if every transition matters. Compare `snapshot.Version` or the root's header generation to avoid unnecessary UI work. Rebuild the relevant view from each received snapshot, and marshal UI updates to the desktop framework's dispatcher.

Cancel the token to interrupt pending waits. Dispose manually acquired enumerators. `await foreach` handles disposal on exit. Closing the file completes pending watches. Stop and await application work before disposing the shared file handle. Holding old snapshots retains their rows and arrays, so release snapshots after each refresh instead of accumulating a history.

## Durability, recovery and checkpoints

A successful file-backed `WriteAsync` return is a durable acknowledgement under the [persistence durability contract](durability.md). The database writes a complete checksummed commit, flushes it, publishes it and confirms its directory entry before advancing the visible snapshot. A header and its page changes recover together. `OpenAsync` validates the checkpoint and replays its matching journal in order. Handle corruption as an error. Keep the schema, key selectors and serialization settings consistent across opens.

Cancellation before commit publication leaves that transaction unpublished. Cancellation requested after publication has passed its cancellation boundary can still accompany a successful commit. A process interruption before the caller receives success can leave either the previous state or a complete new commit. If an I/O failure makes the outcome indeterminate, dispose and reopen to recover before deciding whether to retry. Use the persisted header to reconcile the application request.

`CheckpointAsync` consolidates a committed snapshot and prunes only journal segments covered by the published checkpoint. Later concurrent commits remain for replay. It can still serialize the full cache even when the latest commit changed one page. Cancellation before checkpoint publication leaves the previous checkpoint and journal available. Once publication starts, a cancellation request can arrive too late to stop replacement. A checkpoint does not create an application generation. Closing alone does not checkpoint, and reopening recovers committed journal updates without a prior checkpoint.

Share one open `DatabaseFile` among callers. It holds exclusive ownership through a sibling `.lock` file until disposal, including while checkpointing. A competing open can fail while that handle is live. The lock file can remain after the lease is released. Keep the `.dbrx` file and matching `.wal` directory together. For a single-file copy, stop writes, checkpoint, close, then copy. See [snapshot backups](snapshot-backup.md) for the supported backup API. Checkpoint periodically according to journal growth and acceptable reopen cost. The catalog remains in memory, and legacy checkpoint serialization buffers a complete checkpoint. Account for both live page arrays and transient serialization allocations in the desktop memory budget.

## What reaches disk

The first commit creates the checkpoint. Later ordinary commits write one immutable segment each. For a registered typed table, `TableJournal` encodes the final upserts for touched keys and the original rows for deletions. Avoid deleting a whole root for a one-page change. With a shrinking index, remove stale ordinals in the same transaction as the new count.

In the unencrypted legacy path, `DatabaseFile.SerializeAsync` writes UTF-8 JSON into a growing `ArrayBufferWriter<byte>`. Growth can allocate and copy several large arrays before the final payload is written. The file contains a 32-byte SHA-256 digest followed by that payload. `JournalFiles.ReadAsync` allocates a file-sized array, verifies it and parses a JSON document over the payload. Decoding creates owned byte arrays. A generated JSON contract for `byte[]` still uses Base64. `CheckpointPagedAsync` frames the same serialized snapshot into checked pages. It still encodes the catalog.

SQL `BLOB` owns immutable bytes and exposes a read-only span through `Blob.Bytes`. Projecting mutable bytes makes an owned copy. Ordinary SQL table storage formats the value as escaped text in JSON through `SqlTableStorage.WriteCell` and `Blob.ToString()`. Size depends on byte distribution. A mostly printable index can be smaller than Base64, while arbitrary binary data can expand substantially.

The separate `ReactiveDB.Paged` package accepts increasing keys and up to 64 signed integer columns. `PagedDatabase.AppendAsync` commits a generation, and `PagedSnapshot.ScanAsync` reads rows on demand. It has no keyed replacement or separate catalog checkpoint. The binary trial below keeps old generations, so applications would also need retention, compaction and an index of live chunks.

## Measured cost for a desktop file-search client

**Use typed page rows for incremental writes.** Updating page 22 and its header reduced median allocation from 41.09 MB for a full page refresh to 0.98 MB and cut the journal by 97.7%. Checkpoint and warm open still processed all 44 pages. Batch changes into one transaction and schedule checkpoints outside the interactive update path.

The run used an Intel Core i7-12650H with 32 GB RAM, Windows 11 Pro build 26300, .NET SDK 11.0.100 and .NET 11.0.0 win-x64 Native AOT, Release. Each pair is median / nearest-rank p95. Times are milliseconds and managed allocations are decimal MB measured process-wide with `GC.GetTotalAllocatedBytes(true)`. File lengths are bytes and were constant across samples. The binary rows show file growth in parentheses in the WAL column and total store length in the file column.

| Layout | Changed | Durable commit ms | Commit MB | WAL B (growth) | Checkpoint ms | File B | Warm open ms | Open MB |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Root Base64 | One | 41.62 / 141.60 | 41.071 / 41.080 | 11,230,693 | 35.39 / 164.39 | 11,230,658 | 22.41 / 29.58 | 19.685 / 19.686 |
| Root Base64 | All | 36.91 / 182.34 | 41.071 / 41.081 | 11,230,693 | 34.42 / 152.46 | 11,230,658 | 23.85 / 55.33 | 19.685 / 19.686 |
| Page Base64 | One | 8.80 / 29.66 | 0.981 / 0.981 | 256,944 | 33.47 / 179.24 | 11,232,359 | 22.82 / 37.20 | 19.699 / 19.715 |
| Page Base64 | All | 43.07 / 181.37 | 41.090 / 41.103 | 11,232,397 | 40.75 / 184.85 | 11,232,359 | 23.02 / 47.50 | 19.698 / 19.699 |
| SQL BLOB | One | 7.98 / 28.23 | 1.862 / 1.862 | 209,141 | 89.03 / 171.24 | 9,143,836 | 51.26 / 61.71 | 44.510 / 44.531 |
| SQL BLOB | All | 90.07 / 177.82 | 64.744 / 64.759 | 9,143,788 | 93.28 / 173.44 | 9,143,836 | 52.91 / 69.78 | 44.510 / 44.518 |
| Paged binary | One | 4.44 / 20.12 | 0.453 / 0.453 | — (212,992) | — | 8,962,048 | 8.24 / 10.35 | 0.036 / 0.036 |
| Paged binary | All | 77.87 / 164.26 | 17.746 / 17.746 | — (8,716,288) | — | 17,465,344 | 8.45 / 9.88 | 0.036 / 0.036 |

| Layout | Checkpoint MB, one | Checkpoint MB, all | Open through verification ms, one | Open through verification ms, all |
| --- | ---: | ---: | ---: | ---: |
| Root Base64 | 32.644 / 32.650 | 32.644 / 32.651 | 24.96 / 32.37 | 25.84 / 56.67 |
| Page Base64 | 32.645 / 32.650 | 32.645 / 32.659 | 24.79 / 39.58 | 25.49 / 48.92 |
| SQL BLOB | 56.040 / 56.050 | 56.040 / 56.046 | 53.96 / 64.76 | 55.42 / 71.06 |
| Paged binary | — | — | 63.47 / 70.57 | 118.59 / 126.76 |

Each case starts with a fresh seeded store. The synthetic corpus contains 180,000 NUL-delimited padded UTF-8 filenames in 44 pages of up to 4,096 entries, totaling 8,422,736 bytes. This is a size-matched workload with mostly printable bytes. Each selected page changes its first byte. The root codec always copies and rewrites all pages as a compact array. Typed page rows copy just the selected inputs. The SQL trial projects each selected buffer into an owned BLOB and executes prepared upserts. Both page layouts update the header in the same transaction.

Commit timing includes input ownership, staging and durable publication. WAL size is the new segment length before `CheckpointAsync`. Checkpoint timing excludes disposal. Warm open times only `OpenAsync` after closing, with the OS cache intact. Every trial verifies version, order and all bytes after reopening. The runner rotates layouts and alternates update order, discarding one warmup per case before 21 measured samples per case. The run took 65.7 seconds. Large latency tails make small timing differences inconclusive.

The binary comparison uses a 1 MiB cache and a single implicit root with known page lengths. It packs 496 bytes per row after a generation/page/chunk key. The append implementation clones the reusable 63-long input row. The reader rents a page-sized scratch buffer, compares the reconstructed bytes and returns it in `finally`. Verification scans both generations, including superseded chunks, allocating 18.69 MB for one change and 36.47 MB for a full refresh at the median. Opening the lazy store alone leaves this work outstanding. File growth excludes in-place manifest writes.

Reproduce from the repository root with the Visual Studio Installer directory on PATH for `vswhere.exe`. Run the executable after builds and tests finish.

```powershell
dotnet publish scripts/ClientCache.cs -c Release -r win-x64 -o artifacts/cache
./artifacts/cache/ClientCache.exe
```

### Why warm opens vary

On a Core i7-12650H with 32 GB RAM, Windows 11 Pro build 26300 and .NET 11.0.0
win-x64 Native AOT (workstation GC), we reopened one 11,230,658-byte legacy
root checkpoint seeded in another process. Each process verified all 44 pages
after its first open and each of 12 warm opens. The OS cache stayed warm.
[Per-open CSV](ClientCacheOpens.csv) index 0 is the first open. The table uses
warm process-wide mean decimal MB, nearest-rank median time and counts above
30 MB. The two observed ranges were 19.68–19.71 and 36.46–37.02 MB in ordinary
opens. Processor overrides changed the reported count without pinning threads.

| Reported CPUs | Policy | Mode | Warm MB | p50 ms | Above 30 MB |
| ---: | --- | --- | ---: | ---: | ---: |
| 4 | default | open | 32.90 | 20.86 | 28/36 |
| 5 | default | open | 32.39 | 21.45 | 27/36 |
| 16 | default | open | 31.03 | 26.94 | 48/72 |
| 16 | limit | open | 33.39 | 32.97 | 29/36 |
| 16 | high | open | 31.00 | 26.29 | 48/72 |
| 16 | relaxed | open | 27.73 | 25.46 | 34/72 |
| 16 | default | collect | 36.75 | 23.82 | 72/72 |
| 16 | relaxed | collect | 29.64 | 23.48 | 42/72 |

At 16 CPUs with defaults the median first open allocated 40.42 MB.
`collect` forces a blocking full GC between opens. CSV collection counts
cover only `OpenAsync`. Separate `heap` runs use `GC.GetTotalMemory(true)`
before open, while open and after disposal. At 16 CPUs with defaults the warm
medians were 36,744,864 B allocated, 8,427,848 B retained above baseline,
28,316,688 B transient (allocated minus retained per sample) and 48 B above
baseline after disposal. These process deltas include pooled buffers and can
be negative. In relaxed trial 1, open 1 still held 17,059,056 B above baseline
after disposal. Open 2 allocated 19,702,160 B and retained 8,444,184 B.

`JournalFiles.ReadAsync` allocates the file array once. Hashing and parsing
use slices. The codec decodes 8,422,736 B into owned arrays and copies page
references when growing and finishing its list. In isolation the same
`JsonDocument.Parse` memory overload allocated 72 B on reuse, 16,777,312 B
with the 16 MiB shared buffer held out, then 72 B after release. This proves
a parser pool miss can add 16,777,240 B. One such miss in 12 adds 1.40 MB
to the mean. The data fit varying reuse, but do not identify each miss,
the smaller residual allocations or the historical client's cause. Machine
load varied and even the relaxed runs changed sharply across batches.
Full collections can prompt trimming without guaranteeing eviction.
Pooling the file array would require ownership through document disposal,
including cancellation and failure. Measure that trade-off before changing recovery.

Use a fresh path for `seed`. Run each mode as a separate process with
`DOTNET_PROCESSOR_COUNT` set to 4, 5 or 16. Leave GC overrides unset for
default. For limit set only `DOTNET_GCHeapHardLimit=8000000` (hex, 128 MiB).
For high or relaxed set only `DOTNET_GCHighMemPercent` to `1` or `64`
(hex, effective thresholds 1% and 99%, default 90%). These are diagnostic
settings. No artificial memory load was needed.

```powershell
$exe = './artifacts/cache/ClientCache.exe'
$db = 'artifacts/root.dbrx'
& $exe seed $db
foreach ($mode in 'open','collect','heap','parse') { & $exe $mode $db }
```
