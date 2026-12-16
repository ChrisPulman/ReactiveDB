# Production readiness

ReactiveDB remains under development. Production readiness requires evidence for every open release blocker below, including the full engine scope already requested for this project. Passing coverage alone does not establish correctness, durability or operational suitability.

This file contains open work only. Each task gets its own worktree, agent and reviewable PR. Remove a task only when its acceptance conditions pass for the reviewed implementation and its PR records the evidence. Preserve task identifiers in PR descriptions and commit messages so Git history supplies the completion record. Do not renumber remaining tasks. Split a large task into individually testable follow-up tasks before implementation and retain its original scope until all follow-ups are verified.

## Recovery and correctness blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R01 | Automate backup restoration | TUnit copies both a closed checkpoint and a closed checkpoint with its WAL into independent directories, restores schema, rows and versions, then verifies independent writes and reopening on both frameworks. |
| R02 | Verify concurrent file-backed access | Deterministic gates overlap multiple readers and writers on one shared database. Tests prove snapshot consistency, committed outcomes and checkpoint recovery without sleeps or unbounded waits. |
| R03 | Verify abrupt process exit recovery | A child process exits without disposal after an acknowledged commit and during a staged mutation. Reopening retains acknowledged data, excludes the uncommitted mutation and permits further writes. Run on each supported operating system. |
| R04 | Harden coverage evidence | CI rejects missing, malformed, empty or mismatched library reports. Exact covered and total line and branch counts agree with 100% coverage on both frameworks. Regression checks exercise the rejection cases. |
| R05 | Test a packaged Native AOT consumer | Pack the library, restore it into an independent consumer using the package feed, compile both target frameworks with warnings as errors, publish Native AOT and execute database persistence and reactive examples on each supported operating system. |
| R06 | Exercise interrupted persistent writes | Fault injection covers truncated and corrupted segments, incomplete checkpoint replacement, disk-full and permission failures. Reopening has a documented, tested outcome and never silently accepts partial committed state. |
| R07 | Establish power-loss durability | Define when a write is durably acknowledged, audit flush and replacement behavior, and verify the contract with filesystem and machine interruption experiments. Publish platform-specific guarantees and limitations with reproducible evidence. |
| R08 | Stabilize the storage format and upgrades | Version the checkpoint and journal formats. Keep fixtures from released versions and verify forward rejection, supported migration, rollback protection and recovery of interrupted migrations. |
| R09 | Test transactional invariants under contention | Verify atomic multi-table operations, conflict handling, constraint enforcement, cancellation and disposal races. Compare results against a deterministic serial model and retain failing seeds. |

## API and platform blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R10 | Audit asynchronous execution | Test cancellation during scans, writes, recovery and checkpointing. Document cancellation boundaries and ensure asynchronous operations avoid blocking callers on long-running work. |
| R11 | Verify reactive stream contracts | Test subscription races, ordering, snapshots, slow subscribers, cancellation, disposal and observer failures. Prove bounded resource behavior and document delivery and buffering guarantees. |
| R12 | Establish the supported platform matrix | Publish supported operating systems and CPU architectures. Execute build, TUnit, persistence recovery and Native AOT checks for every claimed combination on .NET 10 and .NET 11 with analyzer versions 5.6.2 and zero warnings. |
| R13 | Stabilize the public API | Review ownership, thread safety, exceptions, nullability, source-generated serialization and disposal. Add API compatibility checks and compile all documented examples against packaged assemblies. |

## Complete engine scope blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R14 | Build and close the SQL conformance inventory | Inventory statements, expressions, transactions, catalog behavior, joins, aggregates, windows and recursion. Implement missing grammar, mutual recursion and multi-level correlation. Each inventory entry has executable semantic and error tests. |
| R15 | Complete types and scalar and aggregate functions | Inventory type conversion, precision, overflow, null semantics, collations, temporal behavior and nested types. Implement missing functions and struct expansion. Verify edge cases and persisted round trips. |
| R16 | Implement page-based storage | Define and implement page layout, allocation, reclamation and integrity validation. Verify large data, crash recovery and compatibility with the documented file contract. |
| R17 | Implement and validate query optimization | Add plan inspection and correctness-preserving optimization with statistics and indexes. Test equivalent results across optimized and reference execution paths and representative data distributions. |
| R18 | Complete vectorized execution | Implement the execution operators needed for the full query scope. Demonstrate result equivalence, cancellation and allocation behavior for scalar and vectorized paths. |
| R19 | Complete interchange and extension capabilities | Inventory required import, export and extension features, including Parquet. Implement pure C# Native AOT-compatible paths and test schema fidelity, invalid input, round trips and platform support. |

## Performance, security and release blockers

| ID | Open task | Required completion evidence |
| --- | --- | --- |
| R20 | Establish representative performance gates | Record reproducible microbenchmarks and end-to-end read, write, join, aggregation and recovery workloads. Measure latency, throughput and allocations across dataset sizes. Agree workload-specific acceptance limits from requirements and keep regression evidence in CI artifacts. |
| R21 | Run sustained resource and capacity tests | Exercise long-lived readers, writers and watches with bounded memory and file growth. Verify behavior near supported data and resource limits and document measured capacity. |
| R22 | Complete security review and malformed-input testing | Review SQL, CSV, snapshot and journal trust boundaries, file paths and dependencies. Fuzz parsers with bounded execution and retain regressions. Resolve findings and publish the security reporting process and supported-version policy. |
| R23 | Complete release supply-chain verification | Rehearse the signed release workflow with actual repository configuration. Verify package and embedded assembly signatures, symbols, provenance and dependency inventory. Test a clean install of the exact signed artifact before publication. |
| R24 | Provide operational guidance and diagnostics | Document safe backup, recovery, integrity checking, storage growth, failure handling and version upgrades. Expose diagnostics sufficient to identify slow queries and persistence failures without revealing sensitive row values. Validate runbooks through automated drills. |
| R25 | Complete release acceptance | Review all remaining tasks and recorded evidence against the requested scope. Resolve release-blocking defects, verify a clean checkout and package, and publish accurate support, compatibility and known-limit documentation before declaring production readiness. |
