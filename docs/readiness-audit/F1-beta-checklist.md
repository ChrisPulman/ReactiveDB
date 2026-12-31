# F1 beta acceptance checklist

The latest complete verification covered the revision merged as `ff7e091d` in [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343): all 12 lanes, the performance comparison on three systems and the three live databases. A candidate gate below is pending until its result identifies the merged release revision and, for package tests, the tested artifact. The checklist leaves R25 open.

- **Verify** refers to `quick` and the 12 `verify` lanes in `verify.yml` (.NET 10 and 11 on six hosts).
- **Performance** refers to Performance on Ubuntu, Windows and macOS in `verify.yml`.
- **Live database** refers to Live database for SQL Server, PostgreSQL and MySQL in `verify.yml`.
- **Extended platforms** means the applicable `platform-engine.yml` jobs in the [beta support matrix](../ExtendedPlatforms.md).
- **Signed rehearsal** covers `sign`, `verify-signatures`, both `verify-installed-package` lanes and application and installer signing and verification in `BuildDeploy.yml` with `verifyOnly=true`.

| Requirement | Evidence | Candidate gate |
| --- | --- | --- |
| R01 Backup and restore | [Restore invariants](R01-R08.md), backup and overlap tests, [operations](../operations.md) | Verify, portable operations and recovery drills |
| R02 Shared-handle contention | [Contention tests](R01-R08.md), one exclusive file owner and modelled shared-handle writes | Verify |
| R03 Forced termination | [Process recovery](R01-R08.md) and [recovery drill](../recovery-drill.md) | Verify, durable acknowledgements and abrupt-writer drills |
| R04 Exact coverage | [Coverage gate and rejection tests](R01-R08.md), [local exact coverage on both targets](../security-review.md#local-tunit-boundary-checks) | Verify, exact 100% line and branch coverage |
| R05 Package consumer | [Isolated Native AOT consumer](R01-R08.md) and historical [signed package install](../installed-release-package.md) | Verify and both signed rehearsal installer-consumer lanes |
| R06 Storage failures | [Boundary and corruption tests](R01-R08.md) and [isolated Linux ENOSPC](../disk-full-recovery-drill.md) | Verify, portable faults and Linux ENOSPC |
| R07 Power loss | [Ext4 machine-loss trials](../power-loss-experiment.md#results-on-30-december-2026) cover ordinary and encrypted checkpoints and three data-key rotation cuts | Replay the claimed profiles for the candidate. Verify process-kill checks cover process interruption |
| R08 Upgrade and rollback | [Released fixtures, forward-version rejection and rollback](R01-R08.md) | Verify, packaged upgrade and pinned-release rollback |
| R09 Transaction invariants | [Serial-model and contention tests](R09-R16.md#r09--transactional-invariants-under-contention) | Verify |
| R10 Asynchronous execution | [Cancellation and mutation handoff](R09-R16.md#r10--asynchronous-execution) | Verify |
| R11 Reactive streams | [Contracts and bounded delivery](R09-R16.md#r11--reactive-stream-contracts), [two-computer acceptance](../TwoComputerAcceptance.md) | Verify |
| R12 Platform matrix | [Beta platform evidence](../ExtendedPlatforms.md), twelve historical lanes, [native symbol diagnostics](../PlatformVerification.md) | Verify and Extended platforms. The owner accepted the upstream macOS symbol warnings as a known limit on 31 December 2026 |
| R13 API stability | [API audit](R09-R16.md#r13--public-api-stability), 11 available released baselines | Verify, every shipping package API comparison and packaged consumers |
| R14 SQL conformance | [SQL witness review](R14-review.md) and positional insert regression | Verify, SQL inventory and integrated tests |
| R15 Types and functions | [Inventory](../TypeFunctionConformanceInventory.md) and conformance evidence. TYPES-14 covers collation operators and diagnostics | Verify, type and function inventory and both packaged Native AOT targets |
| R16 Paged storage | [Allocated-page and crash evidence](R09-R16.md#r16--allocated-pages-reclamation-and-scale), [VM larger-than-RAM proof](../evidence/paged-low-memory/method.txt) | Verify the allocated checkpoint Native AOT kill drill and Extended platforms `paged-memory-limit` |
| R17 Optimizer | [Equivalence corpus](R17-R24.md#r17--query-optimization) | Verify and Performance |
| R18 Vector execution | [Vector, spill, cancellation and shared budget evidence](R18-qualification.md) | Verify and Performance |
| R19 Interchange | [Format inventory](../InterchangeInventory.md), [storage exchange](../cross-framework-storage.md), [shell transfers](../shell-drill.md), [implemented HOST-06 check](../ProductionReadiness.md#installed-windows-association-check) | Verify cross-framework storage exchange and Live database. The hosted `build-ui.yml` **Application (win-x64)** HOST-06 check passed for `44bd038ab` in [run 52865043085](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865043085) |
| R20 Performance | [Relative CI gate](../end-to-end-benchmarks.md#ci-performance-gate) and [absolute local profile](../capacity-soak.md) | Performance |
| R21 Capacity | [Sustained capacity and limits](../capacity-soak.md) | Verify short Native AOT soak. The [one-hour runs](../capacity-soak.md#one-hour-hosted-runs) with the final restart checks passed on Ubuntu and Windows for `44bd038ab`. |
| R22 Security | [Dependencies and trust boundaries](../security-review.md), [two-computer secure-link acceptance](../TwoComputerAcceptance.md) | The owner accepted the desktop SQLite FTS5 finding as a [known limit](../security-review.md#native-dependency-findings). Verify, Extended platforms `browser-engines` after the local WebKit timeouts, signed application and installer verification |
| R23 Signed supply chain | [Prior signed rehearsal](R17-R24.md#r23--signed-release-supply-chain) | Signed rehearsal on exact release artifacts |
| R24 Operations | [Local Windows R25 drills](../operational-drills.md#r25-windows-results) and [operations audit](R17-R24.md#r24--operations-and-diagnostics) | Verify portable recovery, operations, process kill and Linux ENOSPC |
| R25 Release acceptance | This checklist, [IoT scope](IoT.md), [beta support table](../ExtendedPlatforms.md) and [production readiness](../ProductionReadiness.md) | Verify, Performance, Live database, Extended platforms, hosted Windows association and signed rehearsal for the merged candidate |

The [two-computer run](../TwoComputerAcceptance.md) counts as acceptance for the tested Windows x64 link and synchronization scenarios. It recorded 24/24 outcomes across both directions over Tailscale. The separate single-computer development series recorded 72/72.
