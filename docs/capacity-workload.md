# Sustained capacity workload

Run `dotnet run scripts/capacity.cs -- 60 4` from the repository root with a file-based-app capable SDK. Mandatory arguments specify seconds and concurrent writers (1–64). The temporary database is deleted after completion.

Writers insert unique keys alongside a snapshot aggregate reader, active watch, and periodic checkpoints. After draining work and disposing the database, recovery enumerates persisted keys and checks their count against successful writes. A mismatch exits unsuccessfully.

JSON metrics report commits, recovered rows, snapshot reads, watch notifications, checkpoints, elapsed seconds, managed memory endpoints, working set, total database bytes, and mean/maximum write latency. Latency includes write admission and commit; elapsed time includes setup, draining, and recovery.

Results depend on hardware, storage, SDK and background load. This verifies graceful reopen, not process-kill or power-loss recovery. Notifications may coalesce. Memory endpoints do not measure peak memory; mean and maximum do not describe latency percentiles. Inserts grow the database without a row cap, so choose duration according to resources.

Optimistic transaction conflicts abandon the attempted key and continue with the next key; committed rows alone enter the recovery count and latency metrics. Other failures propagate. The `recoveryVerified` field is numeric (1 for success, 0 for mismatch).

`conflicts` counts abandoned attempts. Mean and maximum latency cover successful attempts only. `commitsPerSecond` divides committed rows by the reported elapsed duration, including setup, draining and recovery.

A one-second, two-writer local trial on 2026-12-17 committed and recovered 338 rows, performed 59 snapshot reads and four checkpoints, and emitted 333 watch notifications. This short trial validates operation rather than sustained capacity.

A subsequent 30-second, four-writer trial using the `.dbrx` database filename committed and recovered 4,860 rows, counted 9,063 transaction conflicts, completed 1,661 snapshot reads and 120 checkpoints, and consumed 4,846 watch notifications. Reported elapsed time including recovery was 30.58 seconds, throughput was 158.88 commits/second, and final database size was 45,102 bytes.
