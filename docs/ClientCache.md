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

## Opening and reading by key

For a mutable file-search cache, keep one `DatabaseFile` open and read the
registered typed table by key. Capture the snapshot once, then use
`Rows.TryGetValue` and consume the page as read-only bytes. This lookup
shares the snapshot's existing array. The snapshot keeps the recovered
pages in memory for its lifetime.

```csharp
using ReactiveDB;
using System.Text.Json.Serialization;

var pages = new TableDefinition<(string Root, int Number), CachePage>(
    "cache_pages", static row => (row.Root, row.Number));
var schema = new DatabaseSchema()
    .Register(pages, CacheJson.Default.CachePageArray)
    .Register(new TableDefinition<string, CacheHeader>(
        "cache_headers", static row => row.Root), CacheJson.Default.CacheHeaderArray);
await using var file = await DatabaseFile.OpenAsync("search-cache.dbrx", schema, CancellationToken.None);
var snapshot = file.Current;
var rows = snapshot.Open(pages).Current.Rows;
if (rows.TryGetValue(("root-1", 1), out var page))
{
    ReadOnlySpan<byte> packed = page.Bytes;
    Console.WriteLine(packed.Length);
}

internal sealed record CachePage(string Root, int Number, byte[] Bytes);
internal sealed record CacheHeader(string Root, long Generation, int PageCount);

[JsonSerializable(typeof(CachePage[]))]
[JsonSerializable(typeof(CacheHeader[]))]
internal sealed partial class CacheJson : JsonSerializerContext;
```

The `keyed` mode of `scripts/ClientCache.cs` packs 131,072 deterministic
filenames into 64 pages of 2,048 names. It stores the same UTF-8 data raw or
compressed with Brotli. The typed legacy checkpoints are 11,799,275 and
2,473,831 bytes, respectively. These are synthetic inputs and the client uses
its own codec.

The Windows 11 build 26320 run used an Intel Core i7-1260P, 32 GiB of RAM,
.NET SDK 11.0.101 and .NET 11.0.1 win-x64 Native AOT with workstation GC.
Each pair is median / nearest-rank p95 from 21 samples after three warmups.
Managed allocation is measured process-wide in bytes. The OS cache stays
warm. The single read starts on an opened snapshot, and the 64-read batch
follows it. The batch therefore reuses any Paged cache entries loaded by the
first lookup. Setup and byte verification are outside the read timings.
`Retained` is a separate collected-heap delta per operation in order
**open / one / all**, with the store open. Pool activity can make small
deltas negative.

| Data and layout | File B | Open allocated B | Open ms | One allocated B | One ms | All allocated B | All ms | Retained B |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Raw typed | 11,799,275 | 20,694,512 / 20,719,200 | 36.253 / 44.569 | 0 / 0 | 0.004 / 0.007 | 0 / 0 | 0.030 / 0.034 | 8,862,184 / 184 / −72 |
| Raw format 3 | 22,511,616 | 58,225,208 / 58,250,520 | 117.510 / 128.597 | 0 / 0 | 0.004 / 0.005 | 0 / 0 | 0.031 / 0.039 | 8,862,184 / 184 / −72 |
| Raw SQL | 9,373,128 | 46,004,976 / 46,016,720 | 86.980 / 102.826 | 44,808 / 44,808 | 0.300 / 0.364 | 2,840,064 / 2,840,064 | 8.311 / 21.369 | 8,873,208 / 464 / 3,960 |
| Raw Paged | 9,175,040 | 36,080 / 36,232 | 0.795 / 0.989 | 459,488 / 459,488 | 1.979 / 2.391 | 19,022,144 / 19,023,024 | 76.048 / 82.467 | −14,880 / 293,296 / 757,888 |
| Compressed typed | 2,473,831 | 4,375,200 / 4,375,696 | 8.346 / 9.627 | 0 / 0 | 0.004 / 0.005 | 0 / 0 | 0.021 / 0.024 | 2,980,056 / 1,816 / −72 |
| Compressed format 3 | 3,637,248 | 13,259,464 / 13,259,464 | 21.782 / 26.004 | 0 / 0 | 0.004 / 0.005 | 0 / 0 | 0.022 / 0.024 | 1,867,880 / 184 / −72 |
| Compressed SQL | 6,787,994 | 24,954,568 / 24,954,792 | 133.972 / 136.505 | 44,808 / 44,808 | 0.314 / 0.375 | 2,840,064 / 2,840,064 | 7.341 / 8.239 | 1,878,832 / 464 / −72 |
| Compressed Paged | 1,966,080 | 36,104 / 36,256 | 0.759 / 0.966 | 187,392 / 187,392 | 0.772 / 1.217 | 3,889,344 / 3,889,344 | 14.155 / 19.731 | −14,880 / 144,800 / 906,072 |

SQL uses a prebound equality query for each primary key. `Blob.Bytes` gives
a span over the owned payload. Query execution and result rows still
allocate. Format 3 reconstructs the catalog during open and exposes the
same typed lookup as a legacy checkpoint. Paged has the smallest open
allocation and supports keyed reads via `PagedSnapshot.FindAsync`. Each
lookup returns a separate `long[]` for a chunk. The trial uses a 1 MiB page
cache and reassembles chunks into preallocated caller buffers. The format
requires increasing keys and append-only generations. Applications that
update by key must manage generation selection and retention. For an
append-only cache opened to read a few pages, Paged had the lowest combined
open and lookup allocation in this trial.

| Client work for all 64 pages | Allocated B | Retained B | ms |
| --- | ---: | ---: | ---: |
| Decompress Brotli to UTF-8 buffers | 8,849,432 / 8,849,432 | 8,849,360 | 43.634 / 51.623 |
| Decode raw UTF-8 names | 21,757,976 / 21,760,104 | 21,752,408 | 48.490 / 83.538 |
| Decode UTF-8 names after decompression | 21,757,976 / 21,760,128 | 21,752,408 | 43.244 / 87.751 |

The stage probe measures the legacy typed checkpoint with each input
already available before its stage begins. File input includes I/O
plumbing. Hash and DOM parse invoke the recovery routines. The generated
row-array codec and the Base64-only probe read the same DOM. The index
probe builds the immutable page index from already decoded rows.

| Legacy stage, median allocated B | Raw | Compressed |
| --- | ---: | ---: |
| Allocate file buffer and read | 11,799,760 | 2,474,312 |
| Hash payload slice | 352 | 280 |
| Parse JSON on the warmed path | 144 | 144 |
| Decode full typed row array | 8,861,288 | 1,867,392 |
| Base64 alone, included in the row codec | 8,848,896 | 1,855,000 |
| Row codec remainder, including row array, objects and strings | 12,392 | 12,392 |
| Build typed page index | 4,704 | 4,704 |

Independent stage medians need not sum to the open median. Open also
performs lease acquisition, catalog/header recovery and journal discovery.
The file buffer supplies the parser through document disposal. Hash and
parse take slices of that one buffer. Base64 materializes the owned binary
values that the snapshot keeps. The earlier pool experiment below measured
a 16,777,240-byte increase on a large parser-buffer miss. The keyed run's
warmed parser stayed near its reuse floor. A client that needs only one
page can postpone decompression and UTF-8 decoding until it has the key.
The SQL text path allocates a buffer sized to the escaped text and resizes
it after decoding escapes. The resize copies the decoded bytes. Copying a
mutable application buffer when creating an immutable `Blob` provides
ownership, and reading `Blob.Bytes` shares that owned storage.

Format 3 recovery now uses the owned backing buffer of each verified page
chain, sliced to its actual length. This removes the `MemoryStream.ToArray`
copy for that chain. It still copies each physical page out of the reusable
read buffer and assembles a contiguous image for JSON parsing. The chain
buffers are ordinary managed arrays. The validated slice stays alive through
its consumers.

The before-and-after runs read the same fixture bytes on each runtime.
Both versions allocated 0 B at the median and p95 for one and all 64 typed
lookups. The few-microsecond read timings include the harness.

| Format 3 runtime and data | File B | Open allocated B before → after | Open ms before → after | One ms before → after | All ms before → after | Median open B saved |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| .NET 10 raw | 22,511,616 | 70,381,376 / 87,432,336 → 58,548,112 / 75,602,776 | 133.424 / 147.525 → 137.475 / 163.113 | 0.005 / 0.006 → 0.005 / 0.006 | 0.031 / 0.036 → 0.031 / 0.034 | 11,833,264 |
| .NET 10 compressed | 3,620,864 | 17,661,800 / 18,775,728 → 15,183,264 / 15,183,776 | 24.390 / 33.275 → 24.608 / 28.061 | 0.004 / 0.005 → 0.005 / 0.005 | 0.023 / 0.030 → 0.024 / 0.030 | 2,478,536 |
| .NET 11 raw | 22,511,616 | 70,087,432 / 70,114,400 → 58,233,560 / 75,274,144 | 124.871 / 141.079 → 123.040 / 151.031 | 0.004 / 0.005 → 0.005 / 0.009 | 0.030 / 0.034 → 0.030 / 0.034 | 11,853,872 |
| .NET 11 compressed | 3,637,248 | 15,740,384 / 15,740,648 → 13,259,464 / 13,259,728 | 22.127 / 29.815 → 22.093 / 27.241 | 0.004 / 0.005 → 0.004 / 0.006 | 0.023 / 0.027 → 0.022 / 0.024 | 2,480,920 |

Raw open timing varied across repeats. In reverse order the .NET 10 raw
median was 134.683 → 131.957 ms, and a third pair gave
128.085 → 133.502 ms with p95 falling from 158.442 to 143.386 ms.
The .NET 11 reverse-order raw median was 129.641 → 123.653 ms with p95
falling from 140.923 to 136.536 ms. The allocation reduction repeated on
both runtimes. The raw p95 results changed direction across pairs.

After publishing the Native AOT executable as shown below, run it by itself
with the `keyed` argument. To repeat a comparison on the same checkpoint
bytes, pass a new fixture directory to `keyed`, then pass that directory to
`keyed-format3` in each executable. The directory option preserves the
fixtures for subsequent runs.

## Durability, recovery and checkpoints

A successful file-backed `WriteAsync` return is a durable acknowledgement under the [persistence durability contract](durability.md). The database writes a complete checksummed commit, flushes it, publishes it and confirms its directory entry before advancing the visible snapshot. A header and its page changes recover together. `OpenAsync` validates the checkpoint and replays its matching journal in order. Handle corruption as an error. Keep the schema, key selectors and serialization settings consistent across opens.

Cancellation before commit publication leaves that transaction unpublished. Cancellation requested after publication has passed its cancellation boundary can still accompany a successful commit. A process interruption before the caller receives success can leave either the previous state or a complete new commit. If an I/O failure makes the outcome indeterminate, dispose and reopen to recover before deciding whether to retry. Use the persisted header to reconcile the application request.

`CheckpointAsync` consolidates a committed snapshot and prunes only journal segments covered by the published checkpoint. Later concurrent commits remain for replay. It can still serialize the full cache even when the latest commit changed one page. Cancellation before checkpoint publication leaves the previous checkpoint and journal available. Once publication starts, a cancellation request can arrive too late to stop replacement. A checkpoint does not create an application generation. Closing alone does not checkpoint, and reopening recovers committed journal updates without a prior checkpoint.

Share one open `DatabaseFile` among callers. It holds exclusive ownership through a sibling `.lock` file until disposal, including while checkpointing. A competing open can fail while that handle is live. The lock file can remain after the lease is released. Keep the `.dbrx` file and matching `.wal` directory together. For a single-file copy, stop writes, checkpoint, close, then copy. See [snapshot backups](snapshot-backup.md) for the supported backup API. Checkpoint periodically according to journal growth and acceptable reopen cost. The catalog remains in memory, and legacy checkpoint serialization buffers a complete checkpoint. Account for both live page arrays and transient serialization allocations in the desktop memory budget.

### Choose when to checkpoint

`DatabaseFile.PendingJournal` reports how many commits no checkpoint contains yet, and the size of their segments. The next open replays them. The value is kept in memory, so an application can check it after every commit. ReactiveDB never starts a checkpoint by itself, so no commit has an unexpected delay.

```csharp
using ReactiveDB;

await using var file = await DatabaseFile.OpenAsync("search-cache.dbrx", new DatabaseSchema(), CancellationToken.None);

// Call this after a refresh or before closing.
if (file.PendingJournal is { Segments: >= 8 } or { Bytes: >= 4 * 1024 * 1024 })
{
    await file.CheckpointAsync(CancellationToken.None);
}
```

Choose the limits for the application. Many small segments make the next open slower, and a checkpoint in the default layout writes the whole database. The value has the same meaning for `CheckpointPagedAsync`, `CheckpointFormat3Async` and encrypted files, and is zero after a checkpoint without later commits. Format 3 keeps older segments for recovery. They are not pending, but `reactivedb_database_size()` includes them in `wal_size`.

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

### One row or one row per page

The `layouts` mode of `scripts/ClientCache.cs` stores the same 64 pages with the same generated codec, either in one row or in one row per page with a header. It alternates the two for 201 pairs per case. Each commit after the checkpoint replaces one page. On 31 December 2026 the Native AOT build gave these medians on Windows x64 with .NET 11.0.0 and 16 logical processors:

| Pages | Commits after the checkpoint | One row | Page rows | Median paired difference (95% confidence interval) |
| --- | ---: | ---: | ---: | ---: |
| Raw | 0 | 35.74 ms | 35.47 ms | -0.52 ms (-1.66 to 0.47) |
| Raw | 1 | 69.43 ms | 36.70 ms | -31.37 ms (-33.26 to -30.12) |
| Raw | 8 | 299.99 ms | 41.68 ms | -257.19 ms (-262.25 to -251.22) |
| Brotli | 0 | 6.78 ms | 7.01 ms | 0.17 ms (0.00 to 0.28) |
| Brotli | 1 | 11.92 ms | 7.01 ms | -4.80 ms (-5.17 to -4.65) |
| Brotli | 8 | 63.66 ms | 12.84 ms | -50.46 ms (-51.74 to -49.40) |

- **Page rows do not make an open 3 ms slower.** Without a journal, the difference is at most 0.3 ms for Brotli pages, and none was found for raw pages.
- **Row decoding** explains 0.06 ms (0.03 to 0.10) of the Brotli difference. The rest is too small to divide between index building and other work.
- **Journal replay** decides the result. One row writes and replays all pages for every commit, and page rows only the changed page.

These results apply to this machine and data. They do not include an application's own converter. Run `artifacts/cache/ClientCache.exe layouts` to repeat them, which takes about three minutes.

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
