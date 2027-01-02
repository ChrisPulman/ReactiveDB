# F1 beta acceptance checklist

[Verify 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343) passed all 12 lanes, three performance comparisons and three live databases on PR head `b67380536` (merged as `ff7e091d` with a change to the extended browser runner). [BuildDeploy 53064350764](https://github.com/ChrisPulman/ReactiveDB/actions/runs/53064350764) published [0.1.0-alpha.2](https://github.com/ChrisPulman/ReactiveDB/releases/tag/v0.1.0-alpha.2) from `786c1f9a5`. Neither run qualifies the beta. See the [R01–R24 evidence review](R25-evidence.md).

[#832](https://github.com/ChrisPulman/ReactiveDB/pull/832) is merged. The owner moved [#828](https://github.com/ChrisPulman/ReactiveDB/issues/828), a performance task, to the time after the beta. Keep R25 open. A closed implementation issue does not verify a new package.

Retain the qualifying PR tree and compare it with the merged tree. A manual Verify dispatch runs long performance and live databases but skips the matrix. BuildDeploy calls the matrix and live databases but skips quick and Performance. Run any omitted PR checks on the selected source, including the API comparison, cross-framework exchange, rollback, allocated checkpoint kill and inventory checks. Repeat package checks against the actual release packages. Record hashes separately for the rehearsal and publication builds.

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
| R13 API stability | [API audit](R09-R16.md#r13--public-api-stability), 15 pinned NuGet.org baselines at `0.1.0-alpha.2` | Verify, every shipping package API comparison and packaged consumers |
| R14 SQL conformance | [SQL witness review](R14-review.md) and positional insert regression | Verify, SQL inventory and integrated tests |
| R15 Types and functions | [Inventory](../TypeFunctionConformanceInventory.md) and conformance evidence. TYPES-14 covers collation operators and diagnostics | Verify, type and function inventory and both packaged Native AOT targets |
| R16 Paged storage | [Allocated-page and crash evidence](R09-R16.md#r16--allocated-pages-reclamation-and-scale), [VM larger-than-RAM proof](../evidence/paged-low-memory/method.txt) | Verify the allocated checkpoint Native AOT kill drill and Extended platforms `paged-memory-limit` |
| R17 Optimizer | [Equivalence corpus](R17-R24.md#r17--query-optimization) | Verify and Performance |
| R18 Vector execution | [Vector, spill, cancellation and shared budget evidence](R18-qualification.md) | Verify and Performance |
| R19 Interchange | [Format inventory](../InterchangeInventory.md), [storage exchange](../cross-framework-storage.md), [shell transfers](../shell-drill.md), [implemented HOST-06 check](../ProductionReadiness.md#installed-windows-association-check) | Verify cross-framework storage exchange and Live database. Repeat HOST-06 on the release revision. The hosted `build-ui.yml` **Application (win-x64)** HOST-06 check passed for `44bd038ab` in [run 52865043085](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865043085) |
| R20 Performance | [Relative CI gate](../end-to-end-benchmarks.md#ci-performance-gate) and [absolute local profile](../capacity-soak.md) | Performance |
| R21 Capacity | [Sustained capacity and limits](../capacity-soak.md) | Verify short Native AOT soak. The [one-hour runs](../capacity-soak.md#one-hour-hosted-runs) with the final restart checks passed on Ubuntu and Windows for `44bd038ab`. |
| R22 Security | [Dependencies and trust boundaries](../security-review.md), [two-computer secure-link acceptance](../TwoComputerAcceptance.md) | The owner accepted the desktop SQLite FTS5 finding as a [known limit](../security-review.md#native-dependency-findings). Verify, Extended platforms `browser-engines` after the local WebKit timeouts, signed application and installer verification |
| R23 Signed supply chain | [Prior signed rehearsal](R17-R24.md#r23--signed-release-supply-chain) | Signed rehearsal on exact release artifacts |
| R24 Operations | [Local Windows R25 drills](../operational-drills.md#r25-windows-results) and [operations audit](R17-R24.md#r24--operations-and-diagnostics) | Verify portable recovery, operations, process kill and Linux ENOSPC |
| R25 Release acceptance | This checklist, [IoT scope](IoT.md), [beta support table](../ExtendedPlatforms.md) and [production readiness](../ProductionReadiness.md) | Verify, Performance, Live database, Extended platforms, hosted Windows association and signed rehearsal for the merged candidate |

The [two-computer run](../TwoComputerAcceptance.md) counts as acceptance for the tested Windows x64 link and synchronization scenarios. It recorded 24/24 outcomes across both directions over Tailscale. The separate single-computer development series recorded 72/72.

## Beta evidence to complete

Keep the links and hashes for each stage separate. Replace each pending line only when the evidence exists.

- Candidate CI pending — merged SHA and tree, PR and matrix runs, test totals and skips, exact coverage, clean build and package identities, API and storage comparisons, recovery and power-loss results.
- Platform and performance pending — extended run and skipped profiles, browser and HOST-06 jobs, live databases, three performance reports, and the capacity profile. The owner moved #828 (performance) to the time after the beta.
- R22 pending — dependency review, scan results and signed update checks.
- R23 pending — verify-only run, workflow and source SHAs, version, package and symbol hashes, provenance, signatures, both clean installs, application and installer checks.
- Publication pending — BuildDeploy run, tag and SHA, GitHub release, NuGet.org versions, public archive hashes, signature and install results, and published support and upgrade notes.
- R25 pending — record the final decision and evidence in [#342](https://github.com/ChrisPulman/ReactiveDB/issues/342) and remove the accepted rows from the [open checklist](../ProductionReadiness.md#open-readiness-checklist) in the reviewed closure change.
