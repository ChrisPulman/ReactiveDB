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
