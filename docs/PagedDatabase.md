# Demand-paged V1 column files

Version 0.1.0-beta.1 is a prerelease for evaluation. It is not a stable release and does not promise production readiness.

```shell
dotnet add package ReactiveDB.Paged --prerelease
```

Use `ReactiveDB.Paged` for a growing series of fixed-width measurements with an increasing primary key. It owns one local `.dbrx` file, opened exclusively. Opening reads two commit slots. Rows and the primary index stay on disk until requested. The existing `DatabaseFile` API still opens ordinary relational checkpoints, including older files. Choose a different path for a column file. Never point one writer at a file belonging to the other profile. ReactiveDB never converts a relational file to a column file, neither when it opens nor in the background. To move data, read it with a query and append it to a new column file.

## Write, watch and reopen

Install `ReactiveDB.Paged` in a .NET 10 or .NET 11 console application. The first column is the signed 64-bit primary key. This example uses the second for a sensor reading. Choose a fresh path.

```csharp
using ReactiveDB;
using ReactiveDB.Paged;

namespace Examples;

public static class PagedReadings
{
    public static async Task RunAsync(CancellationToken cancellationToken)
    {
        const long cacheBytes = 64 * 1024;
        await using (var db = await PagedDatabase.OpenAsync("readings.dbrx", 2, cacheBytes, cancellationToken))
        {
            await using var changes = db.WatchAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
            if (!await changes.MoveNextAsync()) return;
            var before = changes.Current;
            await db.AppendAsync(ReadRows(cancellationToken), cancellationToken);
            if (!await changes.MoveNextAsync()) return;
            Console.WriteLine($"Rows went from {before.Count} to {changes.Current.Count}");
        }

        await using var file = await PagedDatabase.OpenAsync("readings.dbrx", 2, cacheBytes, cancellationToken);
        var snapshot = file.Current;
        var measurement = await snapshot.FindAsync(12345, cancellationToken);
        Console.WriteLine(measurement![1]); // 45
        Console.WriteLine(await snapshot.CountAtLeastAsync(1, 90, cancellationToken)); // 10000
        Console.WriteLine($"Cache bytes {file.ResidentBytes}, misses {file.Misses}");

        var readings = file.Current.AsTable("app_readings", "id", "units");
        var engine = new Database([], [new ApplicationTableExtension("sensors", "1.0.0", [readings])]);
        await engine.ExecuteSqlAsync("LOAD sensors", cancellationToken);
        await foreach (var row in engine.Current.QuerySql(
            "SELECT id, units FROM app_readings() WHERE units >= 90 LIMIT 5", cancellationToken))
        {
            Console.WriteLine($"{row["id"]} = {row["units"]}");
        }
    }

    private static async IAsyncEnumerable<long[]> ReadRows(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var i = 1; i <= 100_000; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return [i, i % 100];
            await Task.Yield();
        }
    }
}
```

Watchers receive the initial generation and the latest committed generation.
Slow consumers can skip versions. Keep the file open until readers have
completed. One append commits all rows from its input stream. Subsequent keys
must be strictly greater than the last committed key. A rejected or cancelled
batch publishes no partial result. An empty batch leaves the version unchanged.
The SQL table function pins its selected snapshot. A later append cannot change
an in-flight query. To use a newer generation, bind its own table function.
An append therefore does not notify a SQL subscription over the pinned table.
To react to appends, watch the column file and query each new generation.

The adapter streams bounded batches. Use `FindAsync` directly for a key seek and `CountAtLeastAsync` for a vectorized threshold count. General SQL evaluation may retain additional data, particularly for joins, sorts and grouped aggregates.

A SQL query over the table function reads only what it needs:

| Part of the query | Effect |
| --- | --- |
| `=`, `<`, `<=`, `>` and `>=` between the primary key and an integer, joined by `AND` | A binary search finds the first page, and the scan stops after the last key. Contradicting comparisons read no page. |
| `LIMIT` without a filter | The scan stops at the limit. With a filter, the engine ends the scan as soon as it has enough rows. |
| Selected columns | Only these columns are copied from a page. A page always contains all columns, so this saves memory and not reads. |
| Comparisons with other columns, `OR` and expressions | The engine evaluates them for each row in the key range. |

`ORDER BY`, `GROUP BY`, `DISTINCT`, aggregates and joins read the complete file, because the engine gives no hints for them.

## Budgets

Without a shared budget, each limit has its own scope:

| Setting | Scope |
| --- | --- |
| `cacheBytes` | One open `PagedDatabase`, shared by its snapshots, queries and subscriptions. Two open files have two caches. |
| `query_memory_bytes` and the other [session settings](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/SessionSettings.md) | One running SQL statement. Each subscription evaluates its query as an own statement with an own budget. |

### One budget for statements, subscriptions and page caches

A `MemoryBudget` limits them together. Create it once and give it to each database and column file that shares it. Without it, nothing changes.

```csharp
using ReactiveDB;
using ReactiveDB.Paged;

namespace Examples;

public static class SharedMemory
{
    public static async Task RunAsync(CancellationToken cancellationToken)
    {
        // 64 MiB together, 16 MiB for one statement: up to four statements run at the same time.
        var budget = new MemoryBudget(64 << 20, 16 << 20);
        await using var file = await PagedDatabase.OpenAsync("shared-readings.dbrx", 2, 32 << 20, budget, cancellationToken);
        var readings = file.Current.AsTable("app_readings", "id", "units");
        var engine = new Database([], [new ApplicationTableExtension("sensors", "1.0.0", [readings])]) { MemoryBudget = budget };
        await engine.ExecuteSqlAsync("LOAD sensors", cancellationToken);

        await foreach (var row in engine.Current.QuerySql("SELECT id, units FROM app_readings() ORDER BY units DESC", cancellationToken))
        {
            Console.WriteLine($"{row["id"]} = {row["units"]}");
        }

        Console.WriteLine($"{budget.UsedBytes} of {budget.TotalBytes} bytes, peak {budget.PeakBytes}, waiting {budget.WaitingStatements}");
    }
}
```

`Database` and `DatabaseFile` have the property `MemoryBudget`. Sessions, pooled connections, subscriptions and attachments that a connection opens itself use the budget of their database. A change applies to statements that start later. A borrowed database keeps its own budget. After `USE` selects it, queries lease from that budget, also when the primary database has none.

| Situation | Behavior |
| --- | --- |
| A statement starts | It leases `StatementBytes`, or `query_memory_bytes` when that is lower. It does this at its first step, before it does any work, and returns the lease when it ends, fails, is cancelled or its cursor is closed. |
| A statement needs more than its lease | It spills to disk, or fails with the same `InvalidOperationException` as with `query_memory_bytes`. It never asks the budget for more. |
| No lease is free | The page caches first give pages back. Then the statement waits. Requests are served in order, and a small request does not overtake a large one. The cancellation token of the query stops the wait. |
| A caller reads an open result and starts another statement | Both share the lease of the open result, including an update submitted through [SqlWriteQueue](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/sql-write-queue.md) while reading a logged query. |
| A page is read | It enters the cache when memory is free and no statement waits. Otherwise it replaces the oldest page of its cache. If its cache is empty, the reader receives the page and the cache does not keep it. |
| Several caches fill the budget | A cache that loads a page takes one from the largest cache, until both have about the same size. `cacheBytes` remains the upper limit of each cache. |

Every statement needs a lease, also a small one. `TotalBytes` divided by `StatementBytes` is therefore the number of statements that can run at the same time. A lease must be large enough for the operators of a query, see [Buffer limits](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/BufferLimits.md). Read results to the end or dispose their cursors, because an open result keeps its lease.

The engine recognizes an open result of the same caller when the caller reads the rows directly. If your own `async` method or iterator hides the cursor, the caller can wait for a lease that its own open results hold. Close the outer result first, or pass a cancellation token with a deadline.

An independent operation needs its own lease. This includes writes submitted with execution context flow suppressed and requests sent over a database link, even if the server runs in the same process. When a reader holds the last lease, release it before waiting for an independent operation or for a queue that is draining one.

Three more rules follow from this:

- Await the first step of a result before you start the next statement. Until then, both statements request their own lease.
- Statements that share a lease also share it when their databases have different budgets. The second budget is then not used.
- Use one connection for one caller at a time. A command that waits for memory keeps its connection busy, so a second caller that reads an open result through the same connection can wait forever.

`RestrictedSqlSession` applies neither the budget nor the session settings.

The budget counts leases and cached pages. Pages that a reader still uses, pages that are being read, stored tables, results that the application keeps and the .NET runtime come on top.

## Reproduce a constrained-memory run

On Windows x64 with .NET 11, the example above ran with `16_000_000` in place of `100_000` and a 64 KiB cache. It produced a 257,294,336-byte file, reopened it, found the selected key, counted 1,600,000 readings at or above 90 and returned the first five SQL matches. With a 96 MiB managed heap limit, peak process working set was 122,150,912 bytes. This is one measured run. A managed heap limit does not constrain the OS file cache or native memory.

To reproduce, build the example in Release first, then run the compiled application from a fresh working directory for each trial. In a dedicated PowerShell session, set `$env:DOTNET_GCHeapHardLimit = '0x6000000'` before launching the application. Check `GC.GetGCMemoryInfo().TotalAvailableMemoryBytes` and `System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64`. With 32 MiB (`0x2000000`), the same append, reopen, key lookup and vector count succeeded, but initializing SQL regular expressions exhausted the heap. Reserve additional memory for SQL.

The scoped [paged probe](https://github.com/ChrisPulman/ReactiveDB/blob/main/tests/ReactiveDB.Paged.Probe/Program.cs) generates its own temporary file, validates streamed rows, column counts and seeks, and reports measurements separately for reopen, column scan, row scan, cold lookups and warm lookups. Each cold lookup starts with an empty page cache and fails the run if it reads more than log2(pages) + 1 pages. The file cache of the operating system is not cleared. A warm lookup must read no page. It also reports the effective managed heap limit and whether vector acceleration is active. Build before applying the heap limit, then run the compiled DLL. Increase the final row argument for larger files. Set `DOTNET_EnableHWIntrinsic=0` for a scalar comparison in a separate process. Restore environment variables after the trial.

```powershell
dotnet build tests/ReactiveDB.Paged.Probe -c Release -warnaserror
$env:DOTNET_GCHeapHardLimit = '0x6000000'
dotnet tests/ReactiveDB.Paged.Probe/bin/Release/net11.0/ReactiveDB.Paged.Probe.dll 2000000
```

Process peak working set is cumulative from startup, including file generation in the creating process. The probe now runs three SQL statements on the same file. Each starts with an empty 64 KiB page cache and shares a 1,114,112-byte budget between the cache and a 1 MiB statement lease. The SQL log reports the statement's actual peak buffered bytes and cumulative spill writes separately. The probe checks that only resident pages remain charged after enumeration, the isolated spill directory is empty and the budget returns to zero on close.

The key query selects the last row. The range starts halfway through the file, extends to the last key and stops after five results. Both check every returned key and value and allow at most `floor(log2(data pages)) + 2` misses for the seek and a possible page crossing. The grouped `COUNT(*)` must read every data page once, spill under a 2 GiB disk quota and return every distinct remainder exactly once with its expected frequency. Allow disk space for both the database and spill files.

A focused Windows x64 run on 27 December 2026 used the compiled .NET 10 probe with 8,000,000 rows, a 32 MiB managed heap limit and a Windows Job Object `JOB_OBJECT_LIMIT_PROCESS_MEMORY` limit of 96 MiB. `SetInformationJobObject` and `AssignProcessToJobObject` both succeeded. The 128,663,552-byte file exceeded the 100,663,296-byte OS process committed-memory limit. The process exited successfully after reopen, validating every streamed row, a vectorized threshold count and three seeks. Peak working set was 40,398,848 bytes and cache residency peaked at 65,536 bytes. Reopen, column scan, row scan and seek took 16, 1,028, 1,636 and 13 milliseconds, respectively. The process was attached to the job object immediately after launch, before the measured reopen and reads. Physical RAM and system file-cache qualification were open in that run.

### File larger than guest RAM

On 30 December 2026 a two-vCPU QEMU/KVM Linux x64 guest with 244 MiB configured RAM (255,852,544 bytes), 184,672 KiB usable RAM and zero swap checked a 257,802,240-byte ext4 file. The creating process closed the file and exited. Guest init ran `sync`, wrote `3` to `/proc/sys/vm/drop_caches` and launched a new process. Guest `Cached` was 840 KiB before the second open. See the [method](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/evidence/paged-low-memory/method.txt) and [guest measurements](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/evidence/paged-low-memory/guest.txt).

| Measurement | After generation | After cache drop |
| --- | ---: | ---: |
| Data pages read on open | 0 | 0 |
| Rows checked / values ≥ 90 | 16,000,000 / 1,600,000 | 16,000,000 / 1,600,000 |
| Maximum pages per cold seek / additional pages for 4,000 warm seeks | 14 / 0 | 14 / 0 |
| SQL key / range / aggregate pages | 14 / 14 / 15,733 | 14 / 14 / 15,733 |
| Peak process working set (bytes) | 134,709,248 | 134,955,008 |
| Peak shared reservation (bytes) | 1,114,112 | 1,114,112 |
| Aggregate peak buffered bytes | 536,784 | 543,152 |
| Aggregate spill bytes written | 784,755,257 | 784,747,066 |

Both passes returned key 15,999,999 with value 99, keys 8,000,000–8,000,004 with values 0–4 and 160,000 rows for each value 0–99. No reservations or spill files remained. The scans and SQL used 65,536 cache bytes. The separate warm test retained 50 pages (819,200 bytes) in a 2 MiB cache. Only the boundary between processes cleared the guest file cache.

Use `16000000 create /tmp/measure.dbrx` as probe arguments to generate, check and retain a new file. Use `16000000 verify /tmp/measure.dbrx` to check it again without appending. Both leave the file for the caller.

The successful run used a 96 MiB managed heap and `DOTNET_GCConserveMemory=9`. In earlier 224 MiB guests a 64 MiB heap exhausted memory initializing SQL regexes, and a 96 MiB heap with default GC conservation passed once but the second aggregate ended with signal 9. The cause of that signal is unknown. The experiment used framework-dependent .NET 11. It did not cover Native AOT execution, bare metal, other filesystems or arbitrary SQL.

### Less memory than the file

The [separate cgroup run](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/evidence/paged-low-memory/cgroup.txt) in a 224 MiB guest passed the SQL probe with a 134,217,728-byte limit, swap disabled and a 132,624,384-byte cgroup peak. The [local workflow checks](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/evidence/paged-low-memory/checks.txt) rejected missing SQL output and zero spill. Docker and hosted Actions were not run for this change.

With `constrained` as second argument, the probe also reads its Linux control group and fails unless `memory.max` is smaller than the file and swap is off. This limit includes the file cache. The job `paged-memory-limit` in [platform-engine.yml](https://github.com/ChrisPulman/ReactiveDB/blob/main/.github/workflows/platform-engine.yml) runs on each pull request:

```bash
dotnet build tests/ReactiveDB.Paged.Probe -c Release -f net11.0
docker run --rm --memory=128m --memory-swap=128m \
  -e DOTNET_GCHeapHardLimit=0x6000000 \
  -v "$PWD/tests/ReactiveDB.Paged.Probe/bin/Release/net11.0:/probe:ro" \
  mcr.microsoft.com/dotnet/runtime:11.0 dotnet /probe/ReactiveDB.Paged.Probe.dll 16000000 constrained
```

A local run on 29 December 2026 used rootless Podman on Fedora 45 under WSL 2 with .NET 11. The 257,802,240-byte file had 134,217,728 bytes of memory. `memory.peak` reached exactly this limit and no process was killed. The process working set peaked at 69,148,672 bytes. A cold lookup read at most 14 of 15,735 pages, and warm lookups read none. This historical container run excluded SQL. The updated job requires the three SQL result lines, positive aggregate spill bytes and the completion marker as well as a successful container exit.

## Recovery

A new store is written and flushed under a temporary name, renamed, and its directory is flushed, as for other database files. If the directory flush fails, the open fails. The name can already be visible at that point. Its survival after power loss is uncertain.

`PagedProcessRecoveryTests.RecoverAfterExitDuringAppends` kills a writer process 12 times per run. After each kill it reads the remaining complete acknowledgements from the pipe, reopens the same file and checks every row. The row count must match the last acknowledgement or the end of the one complete batch that was in progress. The operating system stays up throughout this test.

A commit writes and flushes its pages, then its slot, and then the other slot, which records the new version as confirmed. `AppendAsync` returns only after the last flush. This is one more flush than in earlier versions. It lets an open tell an interrupted write from damage:

| State of the file | Result |
| --- | --- |
| A process or computer stopped at any write of a commit | The last confirmed commit opens. If all writes of the new commit are complete except the confirmation, the new commit opens. The open first confirms it, so a later failure cannot take back rows that the caller has seen. |
| The newest slot is damaged, or its write was lost, after `AppendAsync` returned | `InvalidDataException`. The older commit is not used, because acknowledged rows would disappear. |
| The older slot is damaged | The newest commit opens with all rows. The next commit writes the slot again. |
| The newest slot is damaged, but the pages prove an unconfirmed commit | The new commit opens. The open writes the slot again before the next commit can overwrite the older slot. |
| The file is empty or shorter than its newest commit | `InvalidDataException`. A new store is written under a temporary name and gets its name only when it is complete, so an existing empty file is never a new store. |
| A slot or a data page belongs to another store | `InvalidDataException`, when the file opens or when the page is read. Each store has a random identity in its slots and pages. |

An open that reports a failure does not change the file. An open removes `<store>.<guid>.tmp` files of terminated processes.

Files of earlier versions open, and earlier versions can read and extend new files. An earlier version writes neither confirmations nor identities, so these limits apply to its commits: a damaged newest slot is accepted only if the pages prove the whole commit, and is reported otherwise, also when the cause was an interrupted write. A page that an earlier version wrote cannot be recognized as a page of another store. The next commit of the current version protects the file again.

A file of an earlier version whose first commit was interrupted or cancelled opens as an empty store. Its second slot is still empty. If damage replaces the first sector of an acknowledged first commit with zeros, the file looks the same and also opens empty. Later commits are not affected.

`PagedRecoveryTests` opens two files that commit `b298ca09` wrote, in `tests/ReactiveDB.Paged.Tests/Fixtures`:

| File | Content | SHA-256 |
| --- | --- | --- |
| `earlier-commits.dbrx` | Two commits of three rows | `cd1a57b99bfe3f4064d45e572132ca8424aa64e10a64215adcd648eac68c6227` |
| `earlier-cancelled.dbrx` | A first commit of 1,022 rows that was cancelled | `ccac6d6fbb9560404cdf78f8980d73d8a8f83ab657f33272a3256eb3f55dc2e4` |

### Machine interruption

Follow the [power-loss experiment](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/power-loss-experiment.md#reproduce) with a fresh work directory and append `paged` after the subset count, for example `ext4 24 6 4242 random 3 paged`. Omit `paged` for the ordinary relational workload. The checkpoint interval applies only to that workload.

The column workload acknowledges creation at version zero and then appends 2,048 rows per commit. The host records acknowledgements outside the guest. For each replayed disk state, a second guest mounts the disk, opens the file, scans every key and value and checks that the row count equals the version times 2,048. A missing file after creation was acknowledged, a version below the last acknowledgement, an incomplete batch or a failed filesystem check fails the experiment. A complete commit can reach storage before its acknowledgement reaches the host.

On 29 December 2026, four QEMU power cuts and 1,516 replayed states passed for column files. The host was WSL 2 Fedora 45 (`RPF-Fedora45-Dev`, kernel `6.18.58.1-microsoft-standard-WSL2`) with QEMU 11.1.3 and KVM. The guest was Fedora Cloud 45, kernel `7.2.11-300.fc45.x86_64`, running the .NET 11.0.100 SDK's linux-x64 Native AOT build. The same executable ran the ordinary-file checks. Its SHA-256 was `755c7dbea6980a0ff438118bc4ad89b0c5f84da4278e922554e9589fbbda8991`.

Each completed cell represents one VM cut. Counts are passing replay states out of all states checked. The mid-write cut used seed 4242 after 21 acknowledgements. The completion cut used seed 326 after 25 acknowledgements. Both include the initial creation acknowledgement.

| Workload | Filesystem | Mid-write | After completion |
| --- | --- | ---: | ---: |
| Column | ext4 | 441/441 | 525/525 |
| Column | XFS | 251/251 | 299/299 |
| Ordinary | ext4 | Guest boot failed | 477/477 |
| Ordinary | XFS | 215/215 | 261/261 |

The last column-file states reopened at version 20 with 40,960 rows and version 24 with 49,152 rows, respectively. No completed run reported an NBD failure. The ordinary ext4 mid-write guest timed out waiting for its boot partition before the workload started. It produced no cut or recovery evidence.

The experiment assumes the disk honours flushes. It samples unflushed writes using the empty and full sets and three seeded subsets for windows with multiple writes. It does not establish survival of torn sectors, dishonest device caches, physical power loss, or power loss on Windows or macOS.

## Layout and limits

- One writer opens the file exclusively. The clustered primary key is the only index. There are no secondary indexes and no automatic conversions of relational files.
- The profile uses little-endian 16 KiB pages. Two checksummed `DBRXCOL1` slots store generation, column count, row count, data boundary and last key. See [recovery](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/PagedDatabase.md#recovery) for the order of writes. Reopen after any publication failure.
- Each immutable data page contains a header with its position, row count and key bounds, contiguous column vectors and a SHA-256 corruption check. The ordered pages form a clustered primary index. Lookup binary-searches pages then the selected key vector. The file has no separate in-memory key directory. Opening a file does not validate every data page. A page is verified once, when it is read from the file and before any reader sees it. Damage to the file after that is found when the page is read again.
- Set `cacheBytes` to at least 16,384. The shared least-recently-used cache retains whole data pages up to that budget. A disk read does not block readers of other pages. Readers of the same page share one read, and a cancelled reader does not stop it for the others. The cache budget excludes live reader references, metadata, staging a page, SQL execution, and caller-owned results. It is not a process memory cap. Inspect `ResidentBytes`, `Hits` and `Misses`.
- Manifest bounds, schema width and possible row capacity are checked before accepting a generation. Data-page checksums and key ordering are checked before exposing values. A file that is shorter than its newest manifest states fails reopen. Finish readers before disposal; disposal releases cached references and resets resident-byte accounting. Generation, row and page counters reject overflow.
- The initial profile is append-only with 1–64 non-null Int64 columns on little-endian systems. Each commit starts a new page. Batch small writes to limit unused space. There is no automatic conversion, secondary index, update, delete, replicated transaction or general out-of-core SQL guarantee. Stream qualifying data to a separate file and check it before retiring an older store.
