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
| SQL text | Untrusted text may be executed only through a read-only query API or a host-chosen catalog. The host chooses which database, tables and parameters are exposed. | SQL cannot reach the file system, processes, network or dynamic code (SEC-01). `read_csv`, `read_parquet`, `read_json`, `read_text`, `read_blob` and `glob` with paths, `FROM 'path'`, `ATTACH` and `CREATE TABLE AS read_csv(...)` are rejected. `COPY` and `EXPORT`/`IMPORT DATABASE` are rejected unless the host sets `FileTransferRoot`; then they reach only local files under that directory ([sql-copy.md](sql-copy.md)). `LOAD` of a path raises `NotSupportedException`, and `INSTALL`/`LOAD` of an unregistered name raises `ArgumentException`. Nesting is limited to 128 list levels and 128 compound or scope levels (`FormatException`). Regular expressions use a 1-second match timeout. | Findings F4 and F5 fixed. A regression test pins the file-system rejection. |
| SQL parameters | Untrusted values | Parameters are bound as typed values and are never spliced into SQL text. | No findings. |
| CSV | Untrusted bytes | Strict dialect validation, field and record limits in [csv-read-boundaries.md](csv-read-boundaries.md). Path arguments are rejected synchronously. | No findings. |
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
| K4os.Compression.LZ4 | 1.3.8 | Managed LZ4 blocks for Arrow IPC |
| System.IO.Hashing | 10.0.16 | Non-cryptographic xxHash32 checksums for LZ4 frames |
| ZstdSharp.Port | 0.9.1 | Pure C# Zstandard codec for Arrow IPC, Parquet and checkpoints |
| ReactiveUI.Primitives | 11.1.0 | Observable change notifications |
| ReactiveUI.Primitives.Async | 11.1.0 | Asynchronous observable support |
| ReactiveUI.Disposables, ReactiveUI.Primitives.Core, ReactiveUI.Primitives.Async.Core | 11.1.0 | Transitive dependencies of the packages above |

Build-only private assets (StyleSharp, PerformanceSharp and SecuritySharp
analyzers 5.6.2, Roslynator 5.1.0, MinVer 8.0.0 and the ILLink tasks) are not
shipped to consumers. The library has no native dependencies.

The LZ4 and hashing packages were added after the original review. These commands reported no vulnerable or deprecated packages, including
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
| SEC-05 Roles and revocation | Opt-in SQL sessions use host-authenticated roles and persisted grants. Readers and watches check policy at delivery. See [roles and limits](Roles.md). The .NET 10 and 11 suites have full coverage on Windows; Linux and macOS runs remain open. |
| SEC-06 Key rotation and encrypted storage | Implemented as an option. Checkpoints, journal segments, backups and query temporary files use authenticated encryption with host-supplied keys, and both key rotations recover after an interruption. Detecting a rollback to an older valid file needs trusted state outside the database. See [encrypted storage](EncryptedStorage.md). |

The unimplemented targets are known limitations of the current embedded scope.
Release acceptance (R25) carries them into the published known-limits
documentation.
