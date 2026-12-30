# Operational drills

Run the portable drill matrix with

```bash
dotnet run --file scripts/OperationalDrills.cs -c Release -p:TargetFramework=net10.0
```

Each drill causes one fault, disposes the file, opens it again and compares every row with the expected content. It does this for the single-stream, paged and sectioned checkpoint formats. Then it commits another change, opens the file once more, and checks that no temporary file remains and that the log has a shutdown event but no object name, value or path.

| Drill | Expected result |
| --- | --- |
| Cancelled write | No row of the write is present |
| Failed statement | The whole script is rolled back |
| Write deadline | The log has a `timeout` event and nothing is committed |
| Write conflict | One writer commits and the other one fails |
| Blocked publication | The commit fails and the earlier content stays |
| Cancelled checkpoint | The earlier checkpoint and journal stay valid |
| Spill limit | The query fails and removes its temporary files |
| Full diagnostic log | Memory stays bounded, evicted events are counted and queries still run |
| Second owner | The second open fails and the first one continues |
| Backup and restore | The restored file has the same content |
| Export and import | The imported database has the same content |

`verify.yml` runs the matrix for each operating system and target framework. The same jobs run these drills:

| Script or project | Fault |
| --- | --- |
| `tests/ReactiveDB.CheckpointDrill` | A checkpoint writer is killed |
| `scripts/ProcessKillCrashTest.cs` | A process is killed after an acknowledged commit |
| `scripts/AbruptWriterRecovery.cs` | A writer ends without a shutdown |
| `scripts/RecoveryDrill.cs` | Backup, damage and recovery |
| `scripts/PinnedSnapshotDrill.cs` | Readers keep old versions during checkpoints |

Blocked publication stands for a full volume where a test cannot limit the size of a volume. The drill with a real full volume runs on Linux only.

## R25 Windows results

The source tree was `4d98d2f82` (AgentGrid snapshot `43f4c81a`) on Windows 11 x64 build 26320.10270. The SDK was 11.0.101 and the runs used Release with warnings treated as errors. Each test or drill worked in a private temporary directory on the local NTFS volume.

| Drill | .NET 10.0.16 | .NET 11.0.1 |
| --- | --- | --- |
| `OperationalDrills.cs` | 11/11 passed | 11/11 passed |
| `RecoveryDrill.cs` | Passed journal replay, integrity, backup, exact restore and overwrite refusal | Passed the same checks |
| Windows storage-fault cases | Four `StorageFailureTests.StageFailure` and three `StorageReplacementTests.OtherFailure` cases passed | Same seven cases passed |
| `ProcessKillCrashTest.cs`, seed 326 | 40/40 kills, 147 commit acknowledgements verified, 58 backup or restored files verified after the final kill | 40/40 kills, 149 commit acknowledgements verified, 61 backup or restored files verified after the final kill |
| `AbruptWriterRecovery.cs` | Exact acknowledged commit recovered after exit, with no unacknowledged row after interruption during serialization | Both boundaries passed |

The portable matrix exercised all three checkpoint formats, checked the exact recovered rows and verified another commit and reopen after each fault. Its blocked-publication case and the TUnit disk-full injection cover the Windows failure path, including the `ERROR_DISK_FULL` HRESULT. The physical full-volume test requires the isolated Linux tmpfs fixture and was not run on this host. The forced-termination results preserve acknowledged outcomes across process interruption with the operating system still running.

The allocated-checkpoint crash drill first failed on this Windows tree. Both Native AOT publishes succeeded with `-warnaserror`. After termination, the .NET 10 executable reported a sharing violation on `drill.dbrx` during cleanup. The .NET 11 executable reported a sharing violation while opening the image for verification. Initial framework-dependent invocations of the same drill also failed on the locked image (during verification on .NET 10 and cleanup on .NET 11). The drill waits for the child to exit and for the lease sidecar to become available. These failures show that the image was still unavailable after that wait. The preceding portable fault and process-kill results use separate drills.

On 30 December 2026 the drill passed all five boundaries in seven consecutive runs on each target on Windows 11 x64, framework-dependent. It now waits until the image itself is free as well as the sidecar, because Windows can release them at different times. The Native AOT form runs on every lane of the Verify workflow.
