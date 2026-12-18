# Production readiness

ReactiveDB remains under development. Production readiness requires evidence for every open release blocker below, including the full engine scope already requested for this project. Passing coverage alone does not establish correctness, durability or operational suitability.

The blocker tables list open work only. Each task gets its own worktree, agent and reviewable PR. Remove a task only when its acceptance conditions pass for the reviewed implementation and its PR records the evidence. Preserve task identifiers in PR descriptions and commit messages so Git history supplies the completion record. Do not renumber remaining tasks. Split a large task into individually testable follow-up tasks before implementation and retain its original scope until all follow-ups are verified.

## Issue and milestone tracking

The [milestone dashboard](https://github.com/ChrisPulman/ReactiveDB/milestones) counts one issue per readiness requirement, including the eight requirements verified before tracking began. Each requirement counts equally, regardless of implementation effort. Track smaller steps in the issue checklist and link the supporting test or review evidence there.

Use `Refs #number` in a contributing PR. Use `Closes #number` only in the PR that records final verification and removes the completed requirement from this file. Assign the issue to its milestone and leave the PR milestone empty to avoid counting the same work twice.

- [M1 – Durability & Recovery](https://github.com/ChrisPulman/ReactiveDB/milestone/1)
- [M2 – API & Platform Stability](https://github.com/ChrisPulman/ReactiveDB/milestone/2)
- [M3 – SQL Feature Parity](https://github.com/ChrisPulman/ReactiveDB/milestone/3)
- [M4 – Database Engine](https://github.com/ChrisPulman/ReactiveDB/milestone/4)
- [M5 – Data Interoperability](https://github.com/ChrisPulman/ReactiveDB/milestone/5)
- [M6 – Performance & Security](https://github.com/ChrisPulman/ReactiveDB/milestone/6)
- [M7 – Production Release](https://github.com/ChrisPulman/ReactiveDB/milestone/7)

## Recovery and correctness blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R07 | Establish power-loss durability ([#326](https://github.com/ChrisPulman/ReactiveDB/issues/326)) | Define when a write is durably acknowledged, audit flush and replacement behavior, and verify the contract with filesystem and machine interruption experiments. Publish platform-specific guarantees and limitations with reproducible evidence. |
| R08 | Stabilize the storage format and upgrades ([#327](https://github.com/ChrisPulman/ReactiveDB/issues/327)) | Version the checkpoint and journal formats. Keep fixtures from released versions and verify forward rejection, supported migration, rollback protection and recovery of interrupted migrations. |

## API and platform blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R10 | Audit asynchronous execution ([#328](https://github.com/ChrisPulman/ReactiveDB/issues/328)) | Test cancellation during scans, writes, recovery and checkpointing. Document cancellation boundaries and ensure asynchronous operations avoid blocking callers on long-running work. |
| R12 | Establish the supported platform matrix ([#329](https://github.com/ChrisPulman/ReactiveDB/issues/329)) | Publish supported operating systems and CPU architectures. Execute build, TUnit, persistence recovery and Native AOT checks for every claimed combination on .NET 10 and .NET 11 with analyzer versions 5.6.2 and zero warnings. |

### Completed API evidence

**R13 ([#330](https://github.com/ChrisPulman/ReactiveDB/issues/330)).** The
[public API review](api-review.md) records contracts for 71 named exported types
and 379 public member entries on each target. The
[package compatibility gate](api-compatibility.md) compares both target
assemblies with the latest published release and rejects per-framework API
removals. The released baseline for this review was `0.0.1-alpha.3`.

The [packaged example gate](api-compatibility.md#compile-documented-c-examples)
compiled all 33 C# blocks as 22 programs on each target. Local Windows x64
verification passed the warnings-as-errors solution build, the packaged
Native AOT consumer runs, and 5,960 TUnit tests with exact 100% library line
and branch coverage on both .NET 10 and .NET 11.

## Complete engine scope blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R14 | Build and close the SQL conformance inventory ([#331](https://github.com/ChrisPulman/ReactiveDB/issues/331)) | Inventory statements, expressions, transactions, catalog behavior, joins, aggregates, windows and recursion. Implement missing grammar identified by the inventory. Each inventory entry has executable semantic and error tests. |
| R15 | Complete types and scalar and aggregate functions ([#332](https://github.com/ChrisPulman/ReactiveDB/issues/332)) | Inventory type conversion, precision, overflow, null semantics, collations, temporal behavior and nested types. Implement missing functions and check type inference for nested results in empty or all-null queries. Verify edge cases and persisted round trips. |
| R16 | Implement page-based storage ([#333](https://github.com/ChrisPulman/ReactiveDB/issues/333)) | Define and implement page layout, allocation, reclamation and integrity validation. Verify large data, crash recovery and compatibility with the documented file contract. |
| R17 | Implement and validate query optimization ([#334](https://github.com/ChrisPulman/ReactiveDB/issues/334)) | Add plan inspection and correctness-preserving optimization with statistics and indexes. Test equivalent results across optimized and reference execution paths and representative data distributions. |
| R18 | Complete vectorized execution ([#335](https://github.com/ChrisPulman/ReactiveDB/issues/335)) | Implement the execution operators needed for the full query scope. Demonstrate result equivalence, cancellation and allocation behavior for scalar and vectorized paths. |
| R19 | Complete interchange and extension capabilities ([#336](https://github.com/ChrisPulman/ReactiveDB/issues/336)) | Inventory required import, export and extension features, including Parquet. Implement pure C# Native AOT-compatible paths and test schema fidelity, invalid input, round trips and platform support. |

## Performance, security and release blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R20 | Establish representative performance gates ([#337](https://github.com/ChrisPulman/ReactiveDB/issues/337)) | Record reproducible microbenchmarks and end-to-end read, write, join, aggregation and recovery workloads. Measure latency, throughput and allocations across dataset sizes. Agree workload-specific acceptance limits from requirements and keep regression evidence in CI artifacts. |
| R21 | Run sustained resource and capacity tests ([#338](https://github.com/ChrisPulman/ReactiveDB/issues/338)) | Exercise long-lived readers, writers and watches with bounded memory and file growth. Verify behavior near supported data and resource limits and document measured capacity. |
| R22 | Complete security review and malformed-input testing ([#339](https://github.com/ChrisPulman/ReactiveDB/issues/339)) | Review SQL, CSV, snapshot and journal trust boundaries, file paths and dependencies. Fuzz parsers with bounded execution and retain regressions. Resolve findings and publish the security reporting process and supported-version policy. |
| R23 | Complete release supply-chain verification ([#340](https://github.com/ChrisPulman/ReactiveDB/issues/340)) | Rehearse the signed release workflow with actual repository configuration. Verify package and embedded assembly signatures, symbols, provenance and dependency inventory. Test a clean install of the exact signed artifact before publication. |
| R24 | Provide operational guidance and diagnostics ([#341](https://github.com/ChrisPulman/ReactiveDB/issues/341)) | Document safe backup, recovery, integrity checking, storage growth, failure handling and version upgrades. Expose diagnostics sufficient to identify slow queries and persistence failures without revealing sensitive row values. Validate runbooks through automated drills. |
| R25 | Complete release acceptance ([#342](https://github.com/ChrisPulman/ReactiveDB/issues/342)) | Review all remaining tasks and recorded evidence against the requested scope. Resolve release-blocking defects, verify a clean checkout and package, and publish accurate support, compatibility and known-limit documentation before declaring production readiness. |
