# Demand-paged V1 column files

Use `ReactiveDB.Paged` for a growing series of fixed-width measurements with an increasing primary key. It owns one local `.dbrx` file, opened exclusively. Opening reads two commit slots. Rows and the primary index stay on disk until requested. The existing `DatabaseFile` API still opens ordinary relational checkpoints, including older files. Choose a different path for a column file. Never point one writer at a file belonging to the other profile. ReactiveDB never converts a relational file to a column file, neither when it opens nor in the background. To move data, read it with a query and append it to a new column file.

## Write, watch and reopen

Reference [ReactiveDB.Paged](../src/ReactiveDB.Paged/ReactiveDB.Paged.csproj) in a .NET 10 or 11 console application. The first column is the signed 64-bit primary key. This example uses the second for a sensor reading. Choose a fresh path.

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

There is no budget for the whole process. Each limit has its own scope:

| Setting | Scope |
| --- | --- |
| `cacheBytes` | One open `PagedDatabase`, shared by its snapshots, queries and subscriptions. Two open files have two caches. |
| `query_memory_bytes` and the other [session settings](SessionSettings.md) | One running SQL statement. Each subscription evaluates its query as an own statement with an own budget. |

To limit a process, add the cache budgets of all files and the statement budgets of all queries that can run at the same time. Pages that a reader still uses, pages that are being read, and the .NET runtime come on top.

## Reproduce a constrained-memory run

On Windows x64 with .NET 11, the example above ran with `16_000_000` in place of `100_000` and a 64 KiB cache. It produced a 257,294,336-byte file, reopened it, found the selected key, counted 1,600,000 readings at or above 90 and returned the first five SQL matches. With a 96 MiB managed heap limit, peak process working set was 122,150,912 bytes. This is one measured run. A managed heap limit does not constrain the OS file cache or native memory.

To reproduce, build the example in Release first, then run the compiled application from a fresh working directory for each trial. In a dedicated PowerShell session, set `$env:DOTNET_GCHeapHardLimit = '0x6000000'` before launching the application. Check `GC.GetGCMemoryInfo().TotalAvailableMemoryBytes` and `System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64`. With 32 MiB (`0x2000000`), the same append, reopen, key lookup and vector count succeeded, but initializing SQL regular expressions exhausted the heap. Reserve additional memory for SQL.

The scoped [paged probe](../tests/ReactiveDB.Paged.Probe/Program.cs) generates its own temporary file, validates streamed rows, column counts and seeks, and reports measurements separately for reopen, column scan, row scan, cold lookups and warm lookups. Each cold lookup starts with an empty page cache and fails the run if it reads more than log2(pages) + 1 pages. The file cache of the operating system is not cleared. A warm lookup must read no page. It also reports the effective managed heap limit and whether vector acceleration is active. Build before applying the heap limit, then run the compiled DLL. Increase the final row argument for larger files. Set `DOTNET_EnableHWIntrinsic=0` for a scalar comparison in a separate process. Restore environment variables after the trial.

```powershell
dotnet build tests/ReactiveDB.Paged.Probe -c Release -warnaserror
$env:DOTNET_GCHeapHardLimit = '0x2000000'
dotnet tests/ReactiveDB.Paged.Probe/bin/Release/net11.0/ReactiveDB.Paged.Probe.dll 2000000
```

Process peak working set is cumulative from startup, including file generation; each operation also reports current managed bytes and cache residency. These measurements exclude SQL. They do not establish that a file exceeds physical RAM or provide filesystem power-loss qualification.

A focused Windows x64 run on 27 December 2026 used the compiled .NET 10 probe with 8,000,000 rows, a 32 MiB managed heap limit and a Windows Job Object `JOB_OBJECT_LIMIT_PROCESS_MEMORY` limit of 96 MiB. `SetInformationJobObject` and `AssignProcessToJobObject` both succeeded. The 128,663,552-byte file exceeded the 100,663,296-byte OS process committed-memory limit. The process exited successfully after reopen, validating every streamed row, a vectorized threshold count and three seeks. Peak working set was 40,398,848 bytes and cache residency peaked at 65,536 bytes. Reopen, column scan, row scan and seek took 16, 1,028, 1,636 and 13 milliseconds, respectively. The process was attached to the job object immediately after launch, before the measured reopen and reads. Physical RAM and system file-cache qualification were open in that run.

### Less memory than the file

With `constrained` as second argument, the probe also reads its Linux control group and fails unless `memory.max` is smaller than the file and swap is off. This limit includes the file cache. The job `paged-memory-limit` in [platform-engine.yml](../.github/workflows/platform-engine.yml) runs on each pull request:

```bash
dotnet build tests/ReactiveDB.Paged.Probe -c Release -f net11.0
docker run --rm --memory=128m --memory-swap=128m \
  -v "$PWD/tests/ReactiveDB.Paged.Probe/bin/Release/net11.0:/probe:ro" \
  mcr.microsoft.com/dotnet/runtime:11.0 dotnet /probe/ReactiveDB.Paged.Probe.dll 16000000 constrained
```

A local run on 29 December 2026 used rootless Podman on Fedora 45 under WSL 2 with .NET 11. The 257,802,240-byte file had 134,217,728 bytes of memory. `memory.peak` reached exactly this limit and no process was killed. The process working set peaked at 69,148,672 bytes. A cold lookup read at most 14 of 15,735 pages, and warm lookups read none. This limits one container. It does not replace a test on a computer with less RAM.

## Recovery

A new store is written and flushed under a temporary name, renamed, and its directory is flushed, as for other database files. If the directory flush fails, the open fails.

`PagedProcessRecoveryTests` kills a writer process at random moments, opens the file again and checks every row. All acknowledged batches are present, and at most the one complete batch that was being committed follows them.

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

## Layout and limits

- The profile uses little-endian 16 KiB pages. Two checksummed `DBRXCOL1` slots store generation, column count, row count, data boundary and last key. See [recovery](#recovery) for the order of writes. Reopen after any publication failure. This experimental profile still needs independent power-loss verification.
- Each immutable data page contains a header with its position, row count and key bounds, contiguous column vectors and a SHA-256 corruption check. The ordered pages form a clustered primary index. Lookup binary-searches pages then the selected key vector. The file has no separate in-memory key directory. Opening a file does not validate every data page. A page is verified once, when it is read from the file and before any reader sees it. Damage to the file after that is found when the page is read again.
- Set `cacheBytes` to at least 16,384. The shared least-recently-used cache retains whole data pages up to that budget. A disk read does not block readers of other pages. Readers of the same page share one read, and a cancelled reader does not stop it for the others. The budget excludes live reader references, metadata, staging a page, SQL execution, and caller-owned results. It is not a process memory cap. Inspect `ResidentBytes`, `Hits` and `Misses`.
- Manifest bounds, schema width and possible row capacity are checked before accepting a generation. Data-page checksums and key ordering are checked before exposing values. A file that is shorter than its newest manifest states fails reopen. Finish readers before disposal; disposal releases cached references and resets resident-byte accounting. Generation, row and page counters reject overflow.
- The initial profile is append-only with 1–64 non-null Int64 columns on little-endian systems. Each commit starts a new page. Batch small writes to limit unused space. There is no automatic conversion, secondary index, update, delete, replicated transaction or general out-of-core SQL guarantee. Stream qualifying data to a separate file and check it before retiring an older store.
