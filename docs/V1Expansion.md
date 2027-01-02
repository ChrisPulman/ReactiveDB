# ReactiveDB V1 expansion

[Milestone M9](https://github.com/ChrisPulman/ReactiveDB/milestone/9) tracks eight additions included in the beta. They retain the existing reactive APIs, V1 wire protocol and `.dbrx` extension. Applications choose their storage profile explicitly. Existing relational files require no conversion.

## Choose a deployment

| Issue | Available in the beta | Deployment considerations |
| --- | --- | --- |
| [#801 Demand paging](https://github.com/ChrisPulman/ReactiveDB/issues/801) | [PagedDatabase](PagedDatabase.md) opens two commit slots, reads data pages on demand and streams scans. A [swap-free QEMU guest](evidence/paged-low-memory) ran bounded SQL over a file larger than its RAM. | Qualify bare metal and each deployed filesystem. This covers Linux x64 ext4 and three specific SQL queries. |
| [#802 Memory budgets](https://github.com/ChrisPulman/ReactiveDB/issues/802) | Set the page cache budget in bytes and inspect resident bytes, hits and misses. Configure [SQL resources](SessionSettings.md) separately. A [shared budget](PagedDatabase.md#one-budget-for-statements-subscriptions-and-page-caches) limits statements, subscriptions and page caches together. | Stored tables, caller allocations and the .NET runtime are not counted. |
| [#803 Binary storage and indexing](https://github.com/ChrisPulman/ReactiveDB/issues/803) | Checksummed binary pages and a clustered primary key support ordered appends and point lookups. | Verify power loss and recovery on each filesystem. Secondary indexes remain future work for this profile. |
| [#804 Column execution](https://github.com/ChrisPulman/ReactiveDB/issues/804) | Contiguous Int64 columns support vectorized threshold counts, scalar fallback and a streaming SQL table adapter. | Measure the kernel on Arm64. General SQL plans do not automatically use it. |
| [#805 Browser storage](https://github.com/ChrisPulman/ReactiveDB/issues/805) | [BrowserDatabase](BrowserStorage.md) saves relational checkpoint images to IndexedDB from WebAssembly. | A save with older data is refused, so tabs do not overwrite each other. Merge the changes of several tabs in the application. Budget for a complete checkpoint in memory. |
| [#806 Reactive WebSockets](https://github.com/ChrisPulman/ReactiveDB/issues/806) | [V1 WebSocket links](WebSocketLinks.md) carry named operations and push observations over an authenticated connection. | Exercise proxy timeouts and authorization changes in a deployed host. |
| [#807 Platform support](https://github.com/ChrisPulman/ReactiveDB/issues/807) | [Native hosts](ExtendedPlatforms.md), [mobile hosts](MobileEngine.md) and browser WebAssembly have separate qualification paths. | Record native results for each target and device. ReactiveDB.UI remains desktop-only. |
| [#808 Offline synchronization](https://github.com/ChrisPulman/ReactiveDB/issues/808) | [SyncStore](DistributedSync.md) merges durable key/value changes and tombstones across replicas, including after reconnect. | Measure production-size histories. All changes are retained. TLS and WebSocket hosts transfer a history of any length in pages. |

## Which file should I open?

Use the existing relational database for mutable SQL tables, queries and live application state. For example, a factory may store configuration in ordinary tables and stream new readings into a separate ordered column file. The [paged example](PagedDatabase.md) shows how to expose a pinned generation to SQL. Refresh the table binding when a new generation is required. Writes to the two files have independent commit boundaries.

Use separate paths for relational and paged files. The extension alone cannot identify the storage profile. Only the paged profile provides demand loading for the measurement series. The browser adapter persists relational checkpoints. A live subscription delivers current query results while connected and can refresh after reconnect. To reconcile independent offline edits, opt in to the sync store and give each replica a stable, unique identity.

## Verification and handoff

Target 64-bit operating systems only. WebAssembly's linear memory model is independent of the host OS bitness. Run the [platform workflow](../.github/workflows/platform-engine.yml) and keep the [release checks](PlatformVerification.md) in place. Device and browser checks supplement the aggregate TUnit suite.

### Beta platform support

These labels describe earlier runs. Windows 11 is qualified. Windows 10 is outside the target matrix. Configured jobs without a successful run remain pending. See [platform verification](PlatformVerification.md) for the evidence and its limits.

| Target | Verification | Evidence |
| --- | --- | --- |
| Windows 11 | **native run** | X64 PlatformEngine smoke and strict hosted Arm64 matrix passed. |
| Windows Server 2025 | **native run** | Strict hosted x64 matrix passed. |
| macOS | **native run** | Hosted aggregate CI passed on x64 and Arm64. |
| Ubuntu | **native run** | Hosted aggregate CI passed on x64 and Arm64. |
| Debian | **container** | Container recovery passed on x64 and Arm64 in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). |
| Native RHEL | **not verified** | |
| UBI 9.8 | **container** | Container recovery passed on x64 and Arm64 in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). |
| Native Fedora | **not verified** | |
| Fedora 45 container | **container** | Recovery passed on x64 and Arm64 in [run 52865045142](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865045142). |
| Alpine/musl x64 | **container** | SDK-container checks and the recovery passed in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). |
| Alpine/musl arm64 | **container** | Recovery passed in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). |
| Docker | **container** | Standard and Alpine SDK-container checks passed on x64. |
| Raspberry Pi OS | **not verified** | No Raspberry Pi board run. The [hosted userspace](ExtendedPlatforms.md#hosted-raspberry-pi-os-and-embedded-linux) passed on .NET 11. |
| Embedded Linux boards | **not verified** | No board run. The [hosted OpenWrt x64 userspace](ExtendedPlatforms.md#hosted-raspberry-pi-os-and-embedded-linux) passed on .NET 11. |
| Android emulator | **emulator or simulator** | Pixel 7 x64 emulator recovery passed. |
| Physical Android | **not verified** | |
| iOS/iPadOS simulator | **emulator or simulator** | iPhone and iPad recovery passed in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). |
| Physical iPhone/iPad | **not verified** | |
| Playwright Chromium and Firefox | **native run** | Candidate Windows runs passed. See [browser evidence](ExtendedPlatforms.md#browser-runs) for the earlier Windows and Ubuntu runs. |
| Playwright WebKit | **native run** | The earlier revision passed on Ubuntu in [run 52814838489](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52814838489). On Windows five cases timed out. |
| Safari | **not verified** | |
| Mobile browsers | **not verified** | |

```powershell
dotnet build ReactiveDB.slnx -c Release -warnaserror
foreach ($framework in 'net10.0', 'net11.0') {
    dotnet run --project tests/ReactiveDB.Tests -c Release -f $framework --no-build -- --maximum-parallel-tests 6 --coverage --coverage-output-format cobertura --coverage-output coverage.xml
    dotnet run --file scripts/VerifyCoverage.cs -- "tests/ReactiveDB.Tests/bin/Release/$framework/TestResults/coverage.xml"
    dotnet run --file scripts/TestPackageConsumer.cs -- $framework
}
```

Before closing an issue, attach the commit, environment, commands, coverage and any device or recovery evidence. Keep untested paths visible in coverage. Coordinate shared file and protocol changes through the [node task list](readiness-audit/NodeTasks.md).

### M9 review evidence for R25

The review ran on Windows x64 with SDK 11.0.101, .NET 10.0.16 and .NET 11.0.1. This is historical M9 evidence. The later PR results appear below. The required gates for the exact beta release commit were tracked under R25.

| Issue | Historical evidence | Remaining qualification or limitation |
| --- | --- | --- |
| #801 | Earlier Windows process-limit and Podman checks covered scans and seeks. TUnit exercises prior snapshots during append and reopen. A [244 MiB QEMU guest](PagedDatabase.md#file-larger-than-guest-ram) with no swap checked the 257,802,240-byte file twice, including after a guest cache drop. Each SQL seek read 14 pages and the spilling aggregate read all 15,733 data pages. A separate [128 MiB cgroup run](evidence/paged-low-memory/cgroup.txt) also passed SQL. | Framework-dependent .NET 11 on Linux x64 ext4 only. Earlier 224 MiB two-pass qualification failed. Bare metal, other filesystems, Native AOT and hosted CI remain untested for this workload. |
| #802 | TUnit exercises cache eviction and concurrent accounting. Cache disposal waits for the active page read, releases resident pages and rejects later requests. The large-file probe retained 65,536 bytes in the page cache. Pages are read outside the cache lock. Sorts, groups and distinct queries over a column file, also in three simultaneous subscriptions, stay within a finite `query_memory_bytes` and release everything. Parallel sorts, groups, joins, set operations and windows, subscriptions with commits, and parallel page readers stay within one `MemoryBudget` and return the results of unlimited runs. | A long run under memory pressure on each platform. |
| #803 | Paged tests cover corrupt data, torn slot fallback and invalid manifest bounds. Allocated-checkpoint tests inject torn writes at physical write boundaries. The process-kill probe recovered exact WAL rows and verified page reuse at all five boundaries on both targets on retry. An earlier Windows run hit a sharing violation during cleanup. `PagedProcessRecoveryTests` kills the writer of a column file at random moments and checks every acknowledged row. A new column file uses the same directory flush as other database files. | Hardware power loss and filesystem qualification. |
| #804 | Scalar and SIMD probes agree on both targets on x64. The paged suite also verifies threshold and streamed SQL results, including every remainder of the vector width. The comparison of both kernels passed on native Arm64 with Linux, Windows and macOS on both targets in [run 52246866484](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52246866484). | Performance on Arm64 and general SQL planner integration. |
| #805 | Portable tests exercise simultaneous saves, quota failure and retry, legacy and page checkpoint compatibility, and the managed JavaScript adapter contract. Save acknowledgement now waits for the IndexedDB abort event when publication fails. A save compares the stored revision in its transaction, and a tab with older data gets a conflict. [Browser runs](ExtendedPlatforms.md#browser-runs) in Chromium, Firefox and WebKit cover reload, restart, SQL, reactive queries, early checkpoints, real quota errors and two tabs. | Safari and mobile browsers, and eviction by the browser. |
| #806 | The server exposes a pre-upgrade browser Origin allowlist check and an Origin-aware serving overload. A missing principal releases the owned socket. The ordinary and reactive V1 link paths share operation grants and reconnect semantics. TUnit cases use real `wss` connections with a private certificate authority and client certificates, temporary proxy answers, a lost answer to a committed command, and an orderly close. [Browser runs](ExtendedPlatforms.md#browser-runs) in three engines behind a reverse proxy with TLS cover query, command, live query, denied operations, foreign origins, missing sessions and reconnect. | A deployed proxy with its own time limits, and certificate trust in the browser. |
| #807 | PlatformEngine passed on Windows x64 on both targets. Three independent FactorySites processes passed mTLS, live updates, per-site revisions and restart catch-up on loopback on each target. The aggregate tests, which include the paged and sync tests, passed on native Arm64 with Linux, Windows and macOS on both targets in [run 52246866484](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52246866484). | Accepted with emulator and simulator evidence by the owner on 31 December 2026. Physical mobile devices stay **not verified** in the table above, and separate-network FactorySites were not run. The [two-computer acceptance](TwoComputerAcceptance.md) covers the tested Windows link scenarios. |
| #808 | Sync TUnit cases cover shuffled and late batches, tombstones, restart, duplicate identities and clock exhaustion. An authenticated link delivered 1,023 and 1,024 retained changes and surfaced an error at 1,025. Direct exchange and restart recovered all 1,025. The paged transfer exchanged two histories of 1,100 offline edits in both directions over authenticated links with an interruption, and three replicas converged in seeded runs with gaps, interruptions and restarts. A `wss` host served more than 1,100 changes in pages. | Production-scale fault and latency measurements. The [two-computer acceptance](TwoComputerAcceptance.md) covers the tested Windows synchronization scenarios. |

The documented-example verifier compiled 172 C# blocks as 141 programs on `net10.0`. The optional-package audit passed, and the pull request release rehearsal verified 15 NuGet packages and 15 portable symbol packages against the source commit. The complete `net11.0` Native AOT consumer and the core Native AOT consumers on both targets published and ran. The three M9 packages contain both target frameworks and declare the core dependency at the release version. The browser package ships `contentFiles/any/any/reactivedb-storage.js`.

The optional-package catalog declares the core dependency for Avro, Excel, HTTP, ORC and Relational.

The managed browser adapter accepts asynchronous read and write bindings, which the portable TUnit suite exercises with injected functions. The WebAssembly sample owns the module import and JavaScript binding. `tests/ReactiveDB.Browser.EndToEndTests` proves module loading and interop, IndexedDB transactions and quotas, persistence across reloads and tabs, and WebSocket handling through browser TLS, origin and cookies in real browsers. Browser WebSocket APIs expose an opaque upgrade failure when they withhold the HTTP status. The link treats it as temporary and retries, and the application [checks its session](WebSocketLinks.md#which-failures-are-repeated) to end the link after a sign-out. Native clients retry transport failures and the HTTP answers 408, 429, 502, 503 and 504. Other HTTP answers and TLS identity failures end the link.

Portable TUnit cases exercise the paged byte-order guard, interrupted writes and asynchronous enumeration, the sync JSON wire and storage formats, WebSocket reconnection and denial behavior, and the native storage-barrier selector.

On Windows x64 with SDK 11.0.101, the Release solution built with zero warnings and errors under `-warnaserror`. Each full aggregate TUnit run used six parallel tests and a short temporary-directory alias inside the checkout. `VerifyCoverage.cs` exited zero for both Cobertura reports.

| Verification | `net10.0` | `net11.0` |
| --- | --- | --- |
| Aggregate TUnit tests passed | 27,075/27,075 | 27,075/27,075 |
| Gated lines covered | 70,728/70,728 | 70,444/70,444 |
| Gated branches covered | 54,497/54,497 | 54,731/54,731 |
| `ReactiveDB.Paged` lines and branches | 354/354 and 164/164 | 349/349 and 166/166 |
| `ReactiveDB.Browser` lines and branches | 41/41 and 4/4 | 39/39 and 4/4 |
| `ReactiveDB.Sync` lines and branches | 202/202 and 83/83 | 202/202 and 85/85 |

These are the figures of the M9 review. For PR head `b67380536` (merged as `ff7e091d` with a different browser runner), [run 52921859343](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52921859343) passed 29,557 aggregate tests in every lane with exact coverage:

| Project | `net10.0` lines and branches | `net11.0` lines and branches |
| --- | --- | --- |
| `ReactiveDB` | 67,543 and 52,899 | 67,306 and 53,097 |
| `ReactiveDB.Paged` | 591 and 330 | 578 and 336 |
| `ReactiveDB.Browser` | 82 and 10 | 77 and 10 |
| `ReactiveDB.Sync` | 458 and 205 | 461 and 209 |

### Historical M9 integration scope

The following paths record the original M9 integration scope, not a current pull request or an exhaustive inventory of the integrated tree. Each path is relative to the repository root.

| Path | Files |
| --- | --- |
| `src/ReactiveDB.Paged/` | `ColumnPage.cs`, `KeyRange.cs`, `ManifestRecovery.cs`, `PageCache.cs`, `PageLoad.cs`, `PageManifest.cs`, `PageReader.cs`, `PagedDatabase.cs`, `PagedFile.cs`, `PagedSnapshot.cs`, `ReactiveDB.Paged.csproj` |
| `src/ReactiveDB.Browser/` | `BrowserCheckpoint.cs`, `BrowserCheckpointConflictException.cs`, `BrowserDatabase.cs`, `IBrowserCheckpointStore.cs`, `IndexedDbCheckpointStore.cs`, `IVersionedBrowserCheckpointStore.cs`, `ReactiveDB.Browser.csproj`, `reactivedb-storage.js` |
| `src/ReactiveDB.Sync/` | `ReactiveDB.Sync.csproj`, `SyncChange.cs`, `SyncClock.cs`, `SyncHistory.cs`, `SyncJson.cs`, `SyncJsonProperty.cs`, `SyncLinkServer.cs`, `SyncOrigin.cs`, `SyncPages.cs`, `SyncReplica.cs`, `SyncStore.Pages.cs`, `SyncStore.cs` |
| `src/ReactiveDB/` | `Database.Checkpoint.cs`, `DatabaseLinkClient.WebSocket.cs`, `DatabaseLinkServer.WebSocket.cs`, `DatabaseLinkWebSocketStream.cs` |
| `tests/ReactiveDB.Paged.Tests/` | `ColumnPageTests.cs`, `PageCacheTests.cs`, `PagedDatabaseTests.cs`, `ReactiveDB.Paged.Tests.csproj` |
| `tests/ReactiveDB.Paged.Probe/` | `Program.cs`, `ReactiveDB.Paged.Probe.csproj` |
| `tests/ReactiveDB.Browser.Tests/` | `BrowserStorageTests.cs`, `IndexedDbCheckpointStoreTests.cs`, `ReactiveDB.Browser.Tests.csproj` |
| `tests/ReactiveDB.Browser.EndToEndTests/` | `BrowserLimit.cs`, `BrowserLinkTests.cs`, `Browsers.cs`, `BrowserStorageTests.cs`, `Profile.cs`, `PublishedSample.cs`, `ReactiveDB.Browser.EndToEndTests.csproj`, `SampleTab.cs`, `SecureSite.cs`, `TestCertificate.cs`, `TlsReverseProxy.cs` |
| `tests/ReactiveDB.Sync.Tests/` | `ReactiveDB.Sync.Tests.csproj`, `SyncJsonTests.cs`, `SyncStoreTests.cs` |
| `tests/ReactiveDB.Tests/` | `DatabaseLinkSyncTests.cs`, `DatabaseLinkWebSocketTests.cs`, `DatabaseLinkSecureWebSocketTests.cs`, `DatabaseLinkMutualTlsTests.cs` |
| `samples/BrowserStorage/` | `.gitignore`, `BrowserStorage.csproj`, `IndexedDbJavaScript.cs`, `LinkSample.cs`, `LocalStorageJavaScript.cs`, `ObservationQueue.cs`, `Program.cs`, `StorageSample.cs`, `wwwroot/index.html`, `wwwroot/main.js` |
| `samples/FactorySites/` | `FactorySites.csproj`, `Peer.cs`, `Program.cs`, `Provision.cs`, `Site.cs`, `SiteConfig.cs`, `SiteTransport.cs` |
| `samples/MobileEngine/` | `EngineSmoke.cs`, `HostProgram.cs`, `MobileEngine.csproj`, `Platforms/Android/MainActivity.cs`, `Platforms/iOS/AppDelegate.cs`, `Platforms/iOS/Info.plist`, `Platforms/iOS/Program.cs`, `Platforms/iOS/SceneDelegate.cs` |
| `samples/PlatformEngine/` | `PlatformEngine.csproj`, `PlatformEngineTests.cs`, `PlatformJsonContext.cs` |
| `.github/workflows/` | `platform-engine.yml` |
| `docs/` | `BrowserStorage.md`, `DistributedSync.md`, `ExtendedPlatforms.md`, `FactorySites.md`, `MobileEngine.md`, `PagedDatabase.md`, `V1Expansion.md`, `WebSocketLinks.md` |

The original integration also touched these shared files:

- `src/ReactiveDB/AllocatedCheckpoint.cs`, `CheckpointPageFile.cs`, and `CheckpointPages.cs` broaden the checkpoint read paths to `Stream` for in-memory import. `tests/ReactiveDB.Tests/Format3CheckpointTests.cs` exercises that import through a recovered secondary slot. `src/ReactiveDB/StorageBarrier.cs` selects the Linux flags for Android and Darwin calls for iOS and Mac Catalyst. `tests/ReactiveDB.Tests/StorageBarrierTests.cs` exercises platform selection on desktop runners.
- `ReactiveDB.slnx` adds the three libraries, their tests and FactorySites. `tests/ReactiveDB.Tests/ReactiveDB.Tests.csproj` references the three libraries and compiles their shared test sources into the aggregate runner.
- `scripts/ReleasePackages.cs` lists the three M9 package IDs and their core dependency. `scripts/TestPackageConsumer.cs` references one public type from each package in the full release consumer. `scripts/VerifyCoverage.cs` and `.github/workflows/verify.yml` run and report the aggregate coverage gate, including each M9 library. `scripts/VerifyDocumentedExamples.cs` compiles the M9 examples with the optional packages they use.
- `README.md` summarizes the V1 features and links to FactorySites. The R25 coordinator owns the milestone cross-references in the general readiness documentation.
- The WebSocket and sync code depend on the M8 V1 named-operation and subscription implementation. Keep the TCP `DatabaseLink*.cs` implementations, `ReconnectingDatabaseLink.cs`, and `samples/FactoryFlows/` in the M8 scope. The existing `tests/ReactiveDB.RecoveryProbe/` and `tests/ReactiveDB.CheckpointDrill/` are shared verification dependencies.
