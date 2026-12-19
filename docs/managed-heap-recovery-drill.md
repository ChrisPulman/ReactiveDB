# Managed heap exhaustion recovery drill

From the repository root with the .NET 11 SDK and both .NET 10 and .NET 11 runtimes:

```sh
dotnet build scripts/ManagedHeapRecoveryDrill/ManagedHeapRecoveryDrill.csproj -c Release -warnaserror
dotnet run --project scripts/ManagedHeapRecoveryDrill/ManagedHeapRecoveryDrill.csproj -c Release -f net10.0 --no-build
dotnet run --project scripts/ManagedHeapRecoveryDrill/ManagedHeapRecoveryDrill.csproj -c Release -f net11.0 --no-build
```

The app takes no user-supplied paths. It builds outside the capped workers and prepares a fresh database in a unique temporary directory with one checkpoint row and one journal row. The parent starts two short-lived workers sequentially, one for a pending journal commit and one for a replacement checkpoint. Each worker receives `DOTNET_GCHeapHardLimit=4000000` (hexadecimal, 64 MiB) in its own environment. Before opening the database or attempting the probe, the worker requires `GC.GetGCMemoryInfo().TotalAvailableMemoryBytes` to report exactly 64 MiB. If the limit is missing or differs, it exits without attempting the allocation.

Each worker arms a fixture-only JSON converter registered with source-generated metadata. During serialization the converter requests one 72 MiB byte array, above the verified cap. There is no allocation loop and no change to machine or parent-process limits. The worker must observe a real `OutOfMemoryException` from that allocation and confirm that the in-memory committed snapshot did not advance. An unexpectedly successful allocation, a different failure, or a worker timeout fails the drill.

After each worker exits, the parent compares checkpoint and journal bytes, rejects leftover staging or other unexpected files (the lock sidecar is allowed), and uses offline integrity checking to verify the original version and both rows. It then retries the write and checkpoint without the drill-imposed cap and verifies all three rows, the advanced version, and journal pruning. Success prints `PASS` and exits zero; failures exit nonzero. The parent removes its temporary directory on either outcome.

This tests managed allocation refusal **before publication**. It does not simulate host or native memory exhaustion, process death, filesystem capacity failure, or failures after publication. In production, do not assume a process remains fit to serve after an OOM: stop writes, preserve the checkpoint and journal together, and verify integrity and committed contents from a healthy process before retrying. See the [recovery runbook](recovery-drill.md).
