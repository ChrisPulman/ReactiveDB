# Security review and malformed-input testing (R22)

This document records the maintainers' security review of ReactiveDB for
readiness task R22 ([#339](https://github.com/ChrisPulman/ReactiveDB/issues/339)).
It is a repository-internal review, not an independent third-party audit or a
certification. It covers the trust boundaries in
[TechnicalSpecification.md](../TechnicalSpecification.md) chapter 21, the
evidence collected for each boundary, the defects found and fixed, and the
limits that hosts must handle themselves.

Report suspected vulnerabilities privately as described in
[SECURITY.md](../SECURITY.md).

## Scope and method

ReactiveDB is an embedded, in-process library. It runs with the privileges of
the host process. SQL roles use identities authenticated by the host. The review covers the following attack surfaces.

1. Data that the host passes in from an untrusted source: SQL text and
   parameters, CSV, JSON and JSON Lines, Parquet, Arrow IPC streams, GeoJSON,
   WKT and WKB values.
2. Files that an attacker might be able to modify: checkpoint images, write-ahead
   journal segments, backups being restored and table snapshots.
3. File-system paths the library creates or follows.
4. Resource use that an attacker-controlled input could make unbounded.
5. Third-party package dependencies.

For each surface the review read the decoder, recorded the existing bounds,
and ran seeded mutation corpora against it. Exploratory corpora were run
out of process with larger iteration counts. The smaller deterministic corpora
retained in the test suite are described under
[Bounded fuzzing](#bounded-fuzzing). Each distinct pre-fix failure (exception type and throwing frame) was kept as a
regression input.

A decoder passes when every malformed input is either accepted or rejected
with its documented exception type, it terminates within the corpus deadline,
and it leaves no partial files behind. Any other exception type is a finding,
because it breaks the caller's error contract and can expose internal
implementation details.

## Trust boundaries

| Surface | Trust assumption | Existing bounds and controls | Result |
| --- | --- | --- | --- |
| SQL text | Untrusted text may be executed only through a read-only query API or a host-chosen catalog. The host chooses which database, tables and parameters are exposed. | A restricted session starts with no external access (SEC-01). A host can separately opt in to scoped filesystem access, registered remote-object policies or named live-database sources. `read_csv`, `read_parquet`, `read_json`, `read_text`, `read_blob` and `glob` with paths, `FROM 'path'`, `ATTACH` and `CREATE TABLE AS read_csv(...)` are rejected. `COPY` and `EXPORT`/`IMPORT DATABASE` are rejected unless the host sets `FileTransferRoot`; then they reach only local files under that directory ([sql-copy.md](sql-copy.md)). `LOAD` of a path raises `NotSupportedException`, and `INSTALL`/`LOAD` of an unregistered name raises `ArgumentException`. Nesting is limited to 128 list levels and 128 compound or scope levels (`FormatException`). Regular expressions use a 1-second match timeout. | Findings F4 and F5 fixed. A regression test pins the file-system rejection. |
| SQL parameters | Untrusted values | Parameters are bound as typed values and are never spliced into SQL text. | No findings. |
| CSV | Untrusted bytes | Strict dialect validation, field and record limits in [csv-read-boundaries.md](csv-read-boundaries.md). Path arguments are rejected by default. Explicit transfer and object policies govern the configured readers. | No findings. |
| JSON, JSON Lines | Untrusted bytes | `JsonLines` limits each record to `maxRecordBytes`, and the System.Text.Json depth limit applies. SQL JSON functions parse values with `JsonDocument`/`JsonNode`. | Finding F4 fixed. |
| Parquet | Untrusted bytes | The footer is limited to 64 MiB, a column chunk to 256 MiB, a page to 64 MiB, a column to 16 M values, the schema to 65,536 elements and nesting to 64 levels. Zstandard, Brotli and LZ4 pages decompress into buffers of exactly the declared size. | Finding F3 fixed. |
| Arrow IPC | Untrusted bytes | Metadata is limited to 16 MiB, a body to 256 MiB, a batch to 16 M rows and a schema to 65,536 fields. Buffer offsets and lengths are checked before slicing. | No findings. |
| GeoJSON, WKT, WKB | Untrusted values | GeoJSON is limited to 16 MiB and 64 nesting levels. WKB and WKT counts are checked against the remaining input. | No findings. |
| Checkpoints (legacy, `RDBPAGE1`, `RDBRX003`) | Files may be corrupted, or replaced by anyone with write access to the database directory | Each image has a SHA-256 checksum (per page for paged formats). Unknown or future versions are rejected ([forward-version-rejection.md](forward-version-rejection.md)). Lengths are checked against `Array.MaxLength`. | Findings F1 and F2 fixed. |
| Journal segments (`.wal`) | Same as checkpoints | SHA-256 framing, strict 20-digit segment names, contiguous version and parent checks. | Findings F1 and F2 fixed. |
| Backup and restore | The backup source is untrusted | The source is fully validated before anything is written. Restore refuses an existing destination or journal, writes a `{path}.{guid}.tmp` file created with `FileMode.CreateNew` and removes it on failure. | Findings F1 and F2 fixed. The regression test checks that no partial output remains. |
| Table snapshots (`TableStorage`) | Untrusted JSON | Source-generated serializer metadata. Invalid documents raise `JsonException`. | Finding F6 fixed. |
| Extensions | Trusted host code | Extensions are static, compile-time registrations. There is no dynamic assembly or native library loading, so Native AOT is preserved. See [extension-host-policy.md](extension-host-policy.md). | No findings. |

## File paths and sidecar files

- Database paths are canonicalized with `Path.GetFullPath`. Library-created
  names come from that path, never from SQL text or file content: the `.lock`
  file, the `.wal` directory, 20-digit journal segment names, and
  `{path}.{guid}.tmp` and `{path}.{guid}.backup.tmp` staging files. An open
  removes leftover staging files only with these exact names, never through a link.
- SQL `COPY`, `EXPORT DATABASE` and `IMPORT DATABASE` are disabled by default.
  When the host sets `Database.FileTransferRoot` or `DatabaseFile.FileTransferRoot`,
  paths are canonicalized against that directory and must stay inside it. URLs,
  URI schemes, network shares and symbolic links or junctions below the
  root are rejected. `COPY FROM` can expand `*` and `?` in file names. The
  engine checks the directory before enumeration and each input before opening.
  Use a trusted directory because another process could replace a path between
  checking it and opening it. Outputs are staged with `FileMode.CreateNew` and published by
  rename; existing destinations fail unless `OVERWRITE true` is given. Import
  manifests are size-limited and may only contain `CREATE` statements,
  full-text index definitions and foreign keys to add after the rows.
- The `.lock` file is held open with an exclusive handle while a database is
  open, so a second process cannot open the same file concurrently. A symbolic
  link to a database file resolves to the target, so both names share one lock.
  A hard link has its own lock and journal names. Never open one database
  through two hard links.
- Staging files are created with `FileMode.CreateNew`, which fails if the name
  already exists, and they are deleted on failure.
- Restore refuses an existing destination and an existing journal directory,
  so it never merges with or overwrites existing state.
- Symbolic links, ACLs and file modes are inherited from the operating system
  and the host's process settings. ReactiveDB resolves a
  symbolic link to the database file when it opens the file. It does not reject
  links in parent directories or on sidecar files.
  **Host responsibility:** keep the database directory writable only by the
  service identity. Anyone who can write it can replace checkpoints, plant
  journal segments or redirect sidecar paths through links. Checksums detect
  accidental corruption, but they are not authentication against a local
  attacker.

## Resource exhaustion

- Every decoder above validates declared lengths, counts and offsets against
  the remaining input and its fixed limits before allocating, using checked
  arithmetic where lengths are combined.
- Recursion is bounded by the SQL nesting limits, the JSON and GeoJSON depth
  limits and the Parquet schema depth.
- Regular-expression functions use a 1-second timeout.
- Finding F5 fixed: text functions whose result length is computed from
  arguments, such as `repeat`, `lpad` and `rpad`, now check that length first.
- **Host responsibility:** a single valid query can still request a large
  amount of work or memory, for example a large cross join or an aggregation over
  a large input. `query_memory_bytes` and `buffer_max_rows` limit the operators listed in
  [query limits](BufferLimits.md). They do not limit the process, and some
  operators are not charged. Hosts that run untrusted SQL must
  apply a deadline through the `CancellationToken` parameters, cap the process
  memory (for example with a container limit or `GCHeapHardLimit`) and limit
  concurrent queries.

## Findings

| ID | Surface | Defect before the fix | Fix | Regression evidence |
| --- | --- | --- | --- | --- |
| F1 | Checkpoints, journals, backups | A checkpoint, journal segment or backup with a valid checksum but malformed JSON content leaked `InvalidOperationException`, `FormatException`, `KeyNotFoundException`, `ArgumentException`, `IndexOutOfRangeException` or `NullReferenceException` from internal codecs. | `DatabaseSchema.Read` and `Replay` now convert decoder failures to `InvalidDataException` and keep the original exception as `InnerException`. A missing host table registration still raises `InvalidOperationException`, because the host's schema is at fault. | `MalformedInputRegressionTests.RetainedCheckpointsAreInvalidData` replays 20 retained images through open, integrity check and restore. `MalformedJournalCellIsInvalidData` and the recovery fuzz corpus also cover this. |
| F2 | Checkpoints, journals | A JSON `null` in place of a persisted name produced a null reference and a later `NullReferenceException`. | `RecoveryContent.Text` requires a JSON string. | `NullIndexColumnsAreInvalidData`. |
| F3 | Parquet | Metadata text with invalid UTF-8 leaked `DecoderFallbackException`. | It now raises `FormatException`, like other malformed Parquet metadata. Invalid statistics bounds are still reported as absent values. | `parquet/read-text-value-decoder-fallback.parquet` (`RetainedParquetFilesAreFormatErrors`). |
| F4 | SQL JSON functions | Invalid JSON arguments to `json_transform`, `from_json`, `json_set`, `json_insert`, `json_replace`, `json_remove`, `json_contains` and `json_group_structure`, and invalid quoted path tokens, leaked an internal `JsonReaderException`. | `SqlJsonText` maps parser failures to `FormatException`. | Five retained `sql/*.sql` inputs (`RetainedSqlStatementsAreFormatErrors`), `InvalidQuotedJsonPathIsFormatError` and the SQL document corpus. |
| F5 | SQL text functions | A `repeat`, `lpad` or `rpad` result longer than the runtime string or array limit raised `OutOfMemoryException`. | The result length is checked before allocation and raises `OverflowException`, the documented SQL overflow error. | `OversizedRepetitionOverflows`. |
| F6 | `TableStorage` snapshots | A snapshot with a duplicate primary key leaked `InvalidOperationException` instead of the documented `JsonException`. | It now raises `JsonException`. | `StorageTests.InvalidSnapshotIsRejected("[1,2,2]")`. |
| F7 | Avro | Invalid UTF-8 in metadata, the codec name, strings, map keys, UUIDs and skipped text leaked `DecoderFallbackException`. | It now raises `InvalidDataException`. | Six retained `avro/*.avro` files (`RetainedAvroFilesAreInvalidData`). |
| F8 | XLSX | An invalid number leaked `FormatException`, and a long column name leaked `OverflowException`. | Both now raise `InvalidDataException`. | `xlsx/number-format.xlsx`, `xlsx/column-overflow.xlsx` (`RetainedWorkbooksAreInvalidData`), `InvalidCellsAreInvalidData`. |
| F9 | XLSX | A defined name or table could declare the whole sheet, 17 billion cells. Reading it did not end in practice. | A range declared by the workbook is limited to 16,777,216 cells. A range that the caller gives has no such limit. | `xlsx/defined-name-whole-sheet-hang.xlsx`, `DeclaredRangesAreBounded`. |
| F10 | JSON and CSV readers, SQL JSON functions and COPY | A lone surrogate leaked `InvalidOperationException`, and invalid UTF-8 in CSV leaked `DecoderFallbackException`. | They raise the format error of the reader with the position and without a local path. | `json/*.json`, `csv/*.csv` (`RetainedSqlFilesAreFormatErrors`), `TextEncodingErrorTests`. |

F7 to F10 were found after the original review. Except for F9, the review found no hangs, no unbounded allocations driven by declared lengths
and no partial files left after a failure. Arrow IPC, CSV, JSON Lines and the
byte-level corruption of `RDBPAGE1` and `RDBRX003` images produced no findings.

The review also confirmed some intentional behavior, which was not changed:

- A query naming an unknown table raises `KeyNotFoundException`. This is part of the
  public SQL error model, which is reviewed under R13
  ([#330](https://github.com/ChrisPulman/ReactiveDB/issues/330)).
- `bar()` raises `ArgumentOutOfRangeException` for widths above 1,000, as
  documented.

## Bounded fuzzing

The fuzz tests are written in C# with TUnit and run in every test run on .NET 10 and .NET 11. They use
no external tools and are deterministic: each corpus uses a fixed seed and a
fixed case count, so a failure reproduces exactly. `BoundedMutator` applies
seeded byte mutations (bit flips, boundary bytes, overwritten 32-bit lengths,
insertions, removals, truncation and duplication) and JSON structure mutations.
For framed recovery content, the mutated JSON is rehashed so that it gets past
the checksum and reaches the decoders.

| Corpus (`MalformedInputFuzzTests`) | Seeds | Cases | Allowed failure |
| --- | --- | --- | --- |
| Parquet rows and metadata | 12 files covering codecs and dictionary pages | 192 | `FormatException` |
| Arrow IPC streams | Retained `Fixtures/ArrowIpc` streams | 192 | `FormatException`, `NotSupportedException` |
| JSON Lines | 3 documents | 192 | `JsonException` |
| CSV dictionaries and `QueryCsvAsync` | 3 documents with different dialects | 192 | `FormatException` |
| SQL JSON, path, GeoJSON, WKT and WKB functions | `SqlDocumentMutations` | 330 statements | `FormatException`, `OverflowException` |
| Checkpoint, journal and restore JSON with valid checksums | Legacy checkpoint and journal segment | 48 each | `InvalidDataException` |
| Checkpoint bytes: legacy, `RDBPAGE1`, `RDBRX003` | One image of each format | 144 | `InvalidDataException`, or `ArgumentOutOfRangeException` for a page index outside the file |

`ReaderMutationTests` covers the readers below with two seeds, 41077 and 90821.
Each input has a limit of 20 seconds, and of 64 MiB of allocated memory (256 MiB
for workbooks). A test also proves that the limits detect a slow reader, a large
allocation and a wrong exception.

| Corpus (`ReaderMutationTests`) | Cases for each seed |
| --- | --- |
| Avro, five ways of reading | 1,200 |
| ORC, four ways of reading | 1,200 |
| XLSX packages and their XML parts, six ways of reading | 400 |
| SQL statements over CSV, JSON and Parquet files, including COPY | 48 files for each format |
| SQL `read_avro`, `read_orc` and `read_xlsx` | 144 each |

`ParserMutationTests` already covered SQL and CSV mutations. Each corpus has a 120-second timeout and normally completes in a few
seconds. The fuzz tests report each failure with the full input in
hexadecimal.

### Adding a regression

1. Reproduce the failure from the hexadecimal input in the test output.
2. Fix the decoder so that it accepts the input or raises its documented
   exception.
3. Save the smallest input that reproduces the failure under
   `tests/ReactiveDB.Tests/Fixtures/MalformedInput/<surface>/`, give it a
   descriptive name, and add it to
   [PROVENANCE.md](../tests/ReactiveDB.Tests/Fixtures/MalformedInput/PROVENANCE.md).
   `MalformedInputRegressionTests` replays every file in each folder.

## Dependencies

The packaged library depends on these packages:

| Package | Version | Purpose |
| --- | --- | --- |
| K4os.Compression.LZ4 | 1.3.10 | Managed LZ4 blocks for Arrow IPC |
| System.IO.Hashing | 11.0.1 | Non-cryptographic xxHash32 checksums for LZ4 frames |
| ZstdSharp.Port | 0.9.1 | Pure C# Zstandard codec for Arrow IPC, Parquet and checkpoints |
| ReactiveUI.Primitives | 11.2.0 | Observable change notifications |
| ReactiveUI.Primitives.Async | 11.2.0 | Asynchronous observable support |
| ReactiveUI.Disposables, ReactiveUI.Primitives.Core, ReactiveUI.Primitives.Async.Core | 11.2.0 | Transitive dependencies of the packages above |

Build-only private assets (StyleSharp, PerformanceSharp and SecuritySharp
analyzers 5.6.2, Roslynator 5.1.1, MinVer 8.0.0 and the ILLink tasks) are not
shipped to consumers. The library has no native dependencies.

The LZ4 and hashing packages were added after the original review. These historical commands reported no vulnerable or deprecated packages, including
transitive packages, on the review date:

```shell
dotnet list ReactiveDB.slnx package --vulnerable --include-transitive
dotnet list ReactiveDB.slnx package --deprecated --include-transitive
```

NuGet audit runs during every restore. With `-warnaserror`, any advisory
(NU1901–NU1904) fails the build. Release supply-chain verification
(signatures, provenance and a clean install) is tracked separately under R23
([#340](https://github.com/ChrisPulman/ReactiveDB/issues/340)).

## Specification security targets

Chapter 21 of the specification defines six security acceptance targets. Their
status for the current embedded scope is:

| Target | Status |
| --- | --- |
| SEC-01 External access from SQL | `RestrictedSqlSession` starts with no relation grants. Registering a stream does not grant access. `RestrictedSqlSessionTests.SuppliedCsvIsTheOnlyGrantedInput` verifies that aliases and views cannot confer access and that denied paths and redirect-capable resources cause zero opens and requests. |
| SEC-02 Parameter injection | Met by design. Parameters are bound as typed values and never become SQL text. |
| SEC-03 Memory reservations | Implemented for the operators listed in [query limits](BufferLimits.md). A query that exceeds `query_memory_bytes` fails, releases its reservation and temporary files, and aborts its transaction. The account includes retained inputs of ungrouped aggregates and membership sets for `IN` subqueries. See [Resource exhaustion](#resource-exhaustion). |
| SEC-04 Mutated binary fixtures | Met by this review. Seeded corpora mutate lengths, flags, page references and checksums of every checkpoint format within a fixed time budget. Rejected files are left unchanged, and minimized inputs with their seeds are retained. |
| SEC-05 Roles and revocation | Opt-in SQL sessions use host-authenticated roles and persisted grants. Readers and watches check policy at delivery. See [roles and limits](Roles.md). Historical run 52507338115 exercised the library on Linux, macOS and Windows on .NET 10 and 11. Merged historical evidence is recorded in [V1 expansion](V1Expansion.md#m9-review-evidence-for-r25); the exact beta release commit still needs its own run. |
| SEC-06 Key rotation and encrypted storage | Implemented as an option. Checkpoints, journal segments, backups and query temporary files use authenticated encryption with host-supplied keys, and both key rotations recover after an interruption. Detecting a rollback to an older valid file needs trusted state outside the database. See [encrypted storage](EncryptedStorage.md). |

Application-owned row filtering, rollback detection with trusted external state, process-level resource controls and deployed identity and proxy policy remain part of the [R25 operational scope](readiness-audit/IoT.md).

## R25 trust-boundary review

The local boundary review below was recorded for historical tree `4d98d2f82`. It is not evidence for the unpublished 0.1.0-beta.1 release commit. The findings below carry the exact scope of the fixtures and deployments used. Hosted, signed and device evidence is tracked in the [F1 checklist](readiness-audit/F1-beta-checklist.md).

| Boundary | Control and evidence | Remaining qualification |
| --- | --- | --- |
| Secure TCP | `DatabaseLinkTls` uses platform mutual TLS, host-name and certificate chain validation, distinct client/server usage policies and a TLS 1.2 floor. Named operations and subscriptions are granted per authenticated identity and checked again at delivery. `DatabaseLinkTests`, `DatabaseLinkPeerCertificateTests`, `DatabaseLinkMutualTlsTests` and the [two-computer acceptance](TwoComputerAcceptance.md) cover rejection, bounds and lost acknowledgements. | The private PKI fixtures lack a production CRL/OCSP service. Verify live revocation under the deployed PKI. The first-party client disables TLS session resumption. The TCP server options leave resumption at the platform default and check mutual authentication after handshake. Test peer revalidation on attempted resumption before making a server-wide claim. |
| Secure WebSocket | Private native clients use `wss`, chain and host-name checks, a client certificate and direct connections with redirects disabled. The browser uses its platform trust. The HTTP host authenticates the principal and enforces TLS, Origin and connection policy before upgrading. `DatabaseLinkSecureWebSocketTests`, `DatabaseLinkWebSocketPolicyTests`, `BrowserLinkTests` and the [two-computer acceptance](TwoComputerAcceptance.md) cover wrong trust, hostname, missing identity, denied operations and reconnect. | Validate proxy trust, session expiry, connection limits and rate limits in deployment. Playwright fixture certificates are accepted by test configuration. See [WebSocket links](WebSocketLinks.md). |
| Roles and grants | `SqlRoleTests`, `SqlRoleTemporarySessionTests`, `RestrictedSqlSessionTests` and `DatabaseLinkSessionTests` cover default denial, grants, validation and revocation at delivery. | Host authentication, trusted role assignment and row filtering remain application responsibilities. The beta has relation/operation grants. |
| Encrypted files | [Encrypted storage](EncryptedStorage.md) covers checkpoints, WAL, backups and temporary query data. `EncryptedStorageTests`, `EncryptedTamperingTests`, `EncryptedRotationTests` and process recovery check wrong keys, misplaced data and interruption. | Rolling back an entire valid image or deleting recent WAL requires trusted external state to detect. Separate paged and browser formats qualify only the persistence and trust boundaries described in their own guides. |
| File transfers and shell | `COPY`, `EXPORT DATABASE` and `IMPORT DATABASE` require an explicit root. `SqlCopyTests` and `ShellTransferTests` cover default denial, canonical containment, links, read-only sessions and successful in-root transfers. The [shell drill](shell-drill.md) covers the Native AOT shell. | Treat the root and containing filesystem as trusted. Another process with write access can change a path after checks. The shell is a host tool and its other commands have their own permissions. |
| Browser persistence | [Browser storage](BrowserStorage.md) uses IndexedDB transactions and compares the stored revision before saving. Tests cover quota errors, abort, stale tabs, reload and loss. Earlier [real-browser trials](ExtendedPlatforms.md#browser-runs) ran on desktop Chromium, Firefox and WebKit. | The browser origin and its scripts are trusted to read the checkpoint. Browser eviction, private browsing, Safari and mobile browsers remain outside the verified scope. |
| Desktop updater | `ReleaseClient` restricts HTTPS redirects, verifies signed metadata and bounded archive size and digest, and reauthenticates cached data before replacement. `ManifestTrustTests`, `ReleaseClientTests`, `UpdateArchiveTests` and `BundleReplacementTests` cover publisher trust, timestamps, altered input, path containment and failure recovery. | The [signed rehearsal](Releases.md) must verify the exact candidate archive, manifest and signer on the supported platforms. Test revocation fixtures and the production signing path provide different evidence. |
| Installer and file association | `installer/Package.wxs` defines a current-user install, impersonated actions and transactional upgrade. `UiInstallerContent` checks MSI contents against the release archive. Desktop tests cover shell argument and handover handling. | The hosted HOST-06 install, open and uninstall check passed for `44bd038ab` in [run 52865043085](https://github.com/ChrisPulman/ReactiveDB/actions/runs/52865043085). Installation of the exact signed MSI remains part of the release rehearsal. See the [association check](ProductionReadiness.md#installed-windows-association-check). |

### Local TUnit boundary checks

The historical local Release solution build completed with `-warnaserror`, zero warnings and zero errors. Both `ReactiveDB.Tests` runs passed 28,793 cases with zero failures and skips. The aggregate suite includes the mutual TLS, WebSocket, SQL grants, encrypted storage, file transfer, shell, malformed input and managed browser-storage fixtures.

| Core library | Lines | Branches |
| --- | ---: | ---: |
| .NET 10 | 65,162/65,162 | 51,136/51,136 |
| .NET 11 | 64,937/64,937 | 51,324/51,324 |

Mtpunittestmcp read both Cobertura reports. The repository coverage gate verified 75,849 lines and 58,035 branches on .NET 10 and 75,531 lines and 58,279 branches on .NET 11 across all 16 gated projects. On each target, 15 manifest trust cases passed. The initial combined class filter returned only those cases and failed the minimum-count guard. Separate class runs passed all 135 remaining cases per target across release retrieval, desktop updating, archive validation, simulated installer requests, bundle replacement, association and handover. No test case failed or was skipped. The installed product workflow remains a separate gate. The [candidate browser suite](ExtendedPlatforms.md#browser-runs) passed all 14 Chromium and Firefox cases. Five of seven Windows WebKit cases timed out. The historical Ubuntu run passed all seven WebKit cases, as recorded in the browser guide; the beta release commit still needs its hosted browser gate.

### Native dependency findings

- **Desktop SQLite 3.55.0 is an accepted known limit of the beta.** The owner accepted CVE-2026-154739 and CVE-2026-161338 for the desktop application on 31 December 2026. They are not fixed. Open only SQLite files from trusted sources in the workbench until a corrected provider is qualified. The restored Windows x64 `e_sqlite3.dll` reports SQLite 3.55.0, source ID `2026-12-07 14:18:39 c63252be05c68d554991a6c822b67595ea358916c16f2c27d1c611000e56a985`, and `sqlite3_compileoption_used("ENABLE_FTS5") = 1`. The DLL SHA-256 is `5b003f2bda18edbf84cec3c0a8deb2a1b3b7bd1a045937c77f6e698c8b705bb4`. The desktop workbench opens SQLite for both reads and writes. This build matches the affected version and FTS5 configuration for CVE-2026-154739. CVE-2026-161338 separately reports an FTS5 memory-safety issue with additional preconditions. The scope is the native desktop provider. The core package does not import this DLL. The public NuGet package and SQLite release history listed 3.55.0 as latest at review time. Replace the provider when a corrected version is available. [Red Hat CVE-2026-154739](https://access.redhat.com/security/cve/cve-2026-154739) · [CVE-2026-161338](https://github.com/advisories/GHSA-pv8c-gp9v-7f98) · [SQLite NuGet](https://www.nuget.org/packages/SQLite/3.55.0) · [SQLite release history](https://www.sqlite.org/chronology.html)
- **The reported libpng problem cannot be reached through SkiaSharp.** SkiaSharp 3.119.4 lists libpng 1.6.58, which is in the affected range of CVE-2026-46675. The advisory names the sequential read calls up to `png_read_end` as the condition and says that the progressive reader (`png_process_data`) is not affected. The [PNG decoder of Skia in the branch `release/3.119.4`](https://github.com/mono/skia/blob/release/3.119.4/src/codec/SkPngCodec.cpp) uses only `png_process_data` and never calls `png_read_end`. This is a source review, not a test of each native file. Update SkiaSharp when a version with libpng 1.6.59 is available. [SkiaSharp 3.119.4](https://dotnet.github.io/SkiaSharp/docs/releases/3.119.4.html) · [libpng advisory](https://github.com/pnggroup/libpng/security/advisories/GHSA-qvg3-h654-xq3j)
- **The restored Windows x64 HarfBuzz build excludes the reported shaper.** The native DLL from `HarfBuzzSharp.NativeAssets.Win32` 8.3.1.3 reports HarfBuzz 8.3.1 and lists only `ot` from `hb_shape_list_shapers()`. CVE-2026-113679 requires the experimental Wasm shaper. The Windows x64 result is limited to this binary. [HarfBuzz advisory](https://access.redhat.com/security/cve/cve-2026-113679)

The binary checks only queried library identity and advertised feature metadata. No malformed databases or fonts were executed.


### Restored dependency audit

On 30 December 2026, SDK 11.0.101 restored all 15 shipping library projects and the shell and desktop projects. The evidence covers both target frameworks and each of the desktop's six shipping `net11.0` runtime identifiers. It captures 43 distinct project/target graphs, including the Windows graphs selected automatically for the applicable restore. There are 103 unique package versions once SDK download dependencies are also listed. The [resolved version and licence inventory](evidence/r25/dependencies.csv) distinguishes packages with runtime/content entries, other graph dependencies and SDK downloads. Runtime entries in an assets file can include platform variants and are not an archive manifest.

All 17 project reports from `dotnet package list --include-transitive --vulnerable --no-restore --format json` were empty. Restore with `NuGetAuditMode=all` and warnings as errors also succeeded for all six desktop RIDs. The only external audit source was the public NuGet feed. That check reports advisories mapped to NuGet package IDs. Native code embedded inside a NuGet package needs its own review. The native findings above illustrate the difference. Microsoft lists .NET 10.0.16 and 11.0.1 as its December security servicing releases. [NuGet Audit](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages) · [.NET December servicing](https://devblogs.microsoft.com/dotnet/dotnet-and-dotnet-framework-december-2026-servicing-updates/)

| Licence metadata | Package versions |
| --- | ---: |
| MIT | 93 |
| Apache-2.0 | 6 |
| PostgreSQL | 1 |
| Included licence file | 3 |

The Windows ANGLE binaries have BSD-style terms. SqlClient SNI has Microsoft redistribution terms, including downstream terms and indemnification. SQLite is public domain. Desktop packages include `LICENSE` and `THIRD-PARTY-NOTICES.txt`. The latter includes SkiaSharp and HarfBuzzSharp upstream notices, Native AOT runtime notices, the engine's CLDR notice and the Inter font's SIL OFL 1.1 attribution alongside the Avalonia package's MIT licence. Packaging uses the runtime-specific restore and fails on missing licence text. Release checks require both files and key component names in archives, macOS resources and MSI payloads. These checks do not establish legal approval. Review redistribution terms when dependencies change. [Inter licence](https://github.com/rsms/inter/blob/v3.19/LICENSE.txt) · [CLDR package notice](LocaleCollations.md#third-party-notice)
### Registered remote sources

`ReactiveDB.Http` opens an explicitly trusted URL or a host-selected object mapping.
Path and URL validation and disabled redirects limit the request. The host
owns destination, DNS, egress and signing policy. Connectors and live database
adapters receive trusted connection configuration. A restricted SQL session
only sees granted sources. `RestrictedSqlSessionTests.SuppliedCsvIsTheOnlyGrantedInput`
checks that a denied redirect-capable resource causes zero outbound requests.
See [HTTP object trust](HttpObjects.md) and [live databases](LiveDatabases.md).

### Native symbols and publish diagnostics

The macOS Arm64 .NET 11.0.1 Native AOT evidence lists two duplicate debug-map entries (`contract-descriptor.c.o` and `contractpointerdata.cpp.o`) and two unavailable Clang module caches (`_SwiftConcurrencyShims` and `Foundation`). The executable ran, and the diagnostics leave debug information potentially incomplete. On .NET 10, `eng/AppleSymbols.targets` calls `dsymutil` and `strip` directly and keeps diagnostic output visible through `IgnoreStandardErrorWarningFormat`; those lines therefore are not counted as MSBuild warnings. These are distinct from the desktop Native AOT linkage diagnostics called out in `build-ui.yml` for SqlClient and System.Configuration. The upstream [reproduction](https://github.com/dotnet/runtime/issues/138018) links to an [Intel linker issue](https://github.com/dotnet/runtime/issues/136007). That linkage discussion does not establish a correction for the Arm64 symbol bundle or missing module caches. The owner accepted these macOS symbol warnings as a beta known limit on 31 December 2026. Symbols remain potentially incomplete; this disposition does not establish a toolchain correction. Retain the diagnostics from the exact release-commit run. See [platform diagnostics](PlatformVerification.md#known-upstream-warning-macos-26-arm64-net-11-native-aot).
