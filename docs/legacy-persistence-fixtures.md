# Legacy persistence fixtures

New payloads record the embedded time-zone release `2025b` immediately after their commit GUID fields. They use `ReactiveDB/Checkpoint4` and `ReactiveDB/WAL3` or a newer version that the catalog needs: Checkpoint5 and WAL4 for generated columns, Checkpoint6 and WAL5 for named types, Checkpoint7 and WAL6 for SQL tables with a durable identity, which every new SQL table has, Checkpoint8 and WAL7 for quoted names, Checkpoint9 and WAL8 for spatial, vector and collated indexes, Checkpoint10 and WAL9 for roles, and Checkpoint11 and WAL10 for [extension objects](extension-objects.md). A file of another release opens, and [everything that depends on zone rules is rebuilt](ZoneMetadata.md#files-of-another-release). Supported older payloads remain readable without rewriting them. These payload tags do not change physical framing: legacy digest framing, `RDBPAGE1` and `RDBRX003` remain distinct existing container formats.

`legacy.dbrx`, `00000000000000000002.wal` and `unknown.dbrx` in `tests/ReactiveDB.Tests/Fixtures/LegacyR08` are hand-constructed, pinned test vectors, not generated at test time. Each file contains the SHA-256 digest of its UTF-8 JSON payload followed by that payload. The legacy checkpoint stores version 1 of `items` with row `(1, original)`. The journal is version 2, refers to the GUID formed from the first 16 bytes of the legacy payload digest using .NET GUID byte ordering, and adds `(2, journal)`. Its commit GUID is `11111111-2222-3333-4444-555555555555`.

The recovery contract is that the public file API replays this segment over the legacy checkpoint, preserves both rows across a new checkpoint and reopen, and rejects a checksummed checkpoint with an unknown format identifier. The unknown fixture is an independent negative vector. These fixtures demonstrate the stated format compatibility; they are not captured artifacts from a previously released application.

## Migration to paged checkpoints

LegacyMigrationTests migrates these fixtures to the opt-in paged checkpoint with `CheckpointPagedAsync`. It reconstructs restart states before publication (legacy checkpoint, retained segment and an orphaned `<database>.<guid>.tmp` staged image), after publication before segment pruning, and after completion. Each state reopens with version 2, commit `11111111-2222-3333-4444-555555555555` and both rows. Opening leaves the checkpoint and the retained segment byte-for-byte unchanged, removes the orphaned staged image, and completes the migration on retry. After a later commit, restoring the pre-migration legacy checkpoint is rejected as a journal gap without modifying any file, and restoring the paged checkpoint recovers the later commit. This does not change the default checkpoint format.

These tests check the following TechnicalSpecification Chapter 04 rules:

- 04.5: legacy digest-framed JSON stays readable, and opening a file never rewrites or upgrades it.
- 04.2: replay skips covered segment versions and rejects a missing version rather than skipping it.
- 04.6: replaying the same committed boundary twice is idempotent, and redundant WAL retained after checkpoint publication is safe.

This is an in-place re-encoding of the current checkpoint as `RDBPAGE1` page framing. It is not the separate sibling-database migration proposed in 04.5, the generation-3 `RDBRX003` format in 04.4, or STORAGE-14 cancellation and disk-full coverage.

## Version contract

The on-disk versions are independent of NuGet versions and .NET target frameworks. File-backed recovery selects the checkpoint container first, verifies its integrity and checks the versioned payload before rebuilding state:

| Layer | Readable formats | Write policy |
| --- | --- | --- |
| Checkpoint payload | `ReactiveDB/1` derives its commit identity from the payload digest. Checkpoint2 stores the identity, Checkpoint3 supports catalog definitions, Checkpoint4 adds the IANA release and Checkpoint5 to Checkpoint11 add the features listed above. | New checkpoints use Checkpoint4 or the newer version that the catalog needs. |
| Checkpoint container | SHA-256-prefixed JSON; `RDBPAGE1` pages with header version 1; `RDBRX003` with the supported superblock version and feature profile | `CheckpointAsync` is digest-framed; `CheckpointPagedAsync` and `CheckpointFormat3Async` are explicit opt-ins. Opening never rewrites the format. |
| Journal segment | SHA-256-prefixed JSON containing the sequence, parent and commit identities. WAL1 is the original format, WAL2 adds definitions, WAL3 adds the IANA release and WAL4 to WAL10 add the features listed above. | New segments use WAL3 or the newer version that the catalog needs. Replay applies the contiguous uncovered chain and ignores segments already covered by the checkpoint. |

The released baseline supports the current payload versions. See [schemas](Schemas.md) for the catalog entries. [Future-version tests](forward-version-rejection.md) cover checksummed unknown checkpoint and WAL payloads and page headers. The generation-3 tests also reject unsupported superblock versions and feature masks. Unknown required versions are not interpreted as another writable format.

## Older reader coverage

`ZoneMetadataLegacyTests` constructs digest-framed Checkpoint2/WAL1 and Checkpoint3/WAL2 pairs in the test directory. It replays each segment, writes another row, and checks the identity chain and zone version after checkpoint and reopen.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `double-keys.dbrx` | 511 | `F485CC8014FB7A822563ACCD5FB96C7F6BC6F2681F617CB8C029B49F9190CEFC` |
| `double-keys.wal` | 268 | `15DF898D6F0F5E09FCC354463FEADC82B89BBEC11BB1A4F8673F59A050E205A3` |

The `double-keys` pair was written on .NET 10 by the library at commit `ad2d1539`, before `DOUBLE` keys became exact. It holds indexed and unique `DOUBLE` columns with 0.3 and 0.1 + 0.2. `DoubleIdentityTests.EarlierFileGivesExactRows` checks that both values stay separate after opening, a checkpoint and a second opening. The segment is copied as `00000000000000000006.wal`.

## Released package fixtures

The beta baseline is [ReactiveDB 0.1.0-alpha.2 on NuGet.org](https://www.nuget.org/packages/ReactiveDB/0.1.0-alpha.2) from `786c1f9a5`. Its repository-signed archive has SHA-256 `82084F043BF27BE80FAA3F5A099CF56A261D7488B19C169B08177749E85CF989`.

The earlier regression baseline is the author-signed [GitHub release asset](https://github.com/ChrisPulman/ReactiveDB/releases/download/v0.1.0-alpha.1/ReactiveDB.0.1.0-alpha.1.nupkg) for `ReactiveDB` `0.1.0-alpha.1`, from commit `e2ba77553d26f0ef0dbebae0baf7ff8e910a38ef`. Its SHA-256 is `C3636B5FB4E70F269568B4A53127F930366D7E86009AC8EC057EB464718D7DBF`. The tests retain its data files. The rollback drill runs only the alpha.2 reader.

The capture command verifies the pinned archive, restores it from an isolated local feed, and uses NuGet.org for dependencies. It uses a new directory and generates fresh commit identities on every run.

```sh
dotnet run --file scripts/ReleasedStorageRollback.cs -c Release -p:TargetFramework=net10.0 -- --capture 0.1.0-alpha.2 <new-directory>
```

The consumer creates two histories in separate databases.

- The paged checkpoint contains row `(1, checkpoint)`. Segment `00000000000000000003.wal` adds `(2, journal)`. `ReleasedPackageFixtureTests` checks recovery of the exact commit, interrupted publication, cancellation, pruning and rollback.
- The `-catalog` checkpoint uses `RDBRX003`. Segment `00000000000000000012.wal` adds a row using the sequence. `ReleasedCatalogFixtureTests` checks the schema, macro, view, sequence, constraints, unique index and typed values before and after publishing each checkpoint layout.

The .NET 10 Native AOT reader produced the following fixtures on Windows x64.
The [alpha.2 manifest](../tests/ReactiveDB.Tests/Fixtures/LegacyR08/0.1.0-alpha.2.sha256)
and the [alpha.1 manifest](../tests/ReactiveDB.Tests/Fixtures/LegacyR08/0.1.0-alpha.1.sha256)
pin each release's two checkpoints and WAL6 segments. Both fixture test classes run against both versions.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `0.1.0-alpha.2.dbrx` | 4096 | `113DBE9B41FC04D8A0278D9B6128A0BD7E9C93617036D30B787FAF2B9314B28B` |
| `0.1.0-alpha.2.wal` | 177 | `AB6F46FA95D9914EAF0BFD488B6F1A5CE9ED05CB42A16D618A2FB1534E29B105` |
| `0.1.0-alpha.2-catalog.dbrx` | 196608 | `C4C20C18A207EF011E916F5B9D65AEBD16014685FBF320B12BAA2D7D2DBE8DC3` |
| `0.1.0-alpha.2-catalog.wal` | 226 | `0A4F0A8BB8845AA942F207361E8BF561670F1E68009F20134132CB536B7FE69C` |
| `0.1.0-alpha.1.dbrx` | 4096 | `F636CFFDE99EBB6281EB181837D0FCECFC5917DD7373F0A839CFA93E0B25A372` |
| `0.1.0-alpha.1.wal` | 177 | `C4CD6B14FBD4E734F48B0D21ACF197D6F0F3FF2E448E8D806523A81A586819F1` |
| `0.1.0-alpha.1-catalog.dbrx` | 196608 | `E14E16E2595416924C1CB46C8B3D558743A9BD136BF35C68482E5443711A6446` |
| `0.1.0-alpha.1-catalog.wal` | 226 | `B014DCB4623AAD0CECB01A2571263FA002119992F17701A779CC1052D0EB99E5` |

## Released package rollback acceptance

Run both commands with the Native AOT prerequisites installed and access to NuGet.org.

```sh
dotnet run --file scripts/ReleasedStorageRollback.cs -c Release -p:TargetFramework=net10.0 -p:TreatWarningsAsErrors=true -p:MSBuildTreatWarningsAsErrors=true
dotnet run --file scripts/ReleasedStorageRollback.cs -c Release -p:TargetFramework=net11.0 -p:TreatWarningsAsErrors=true -p:MSBuildTreatWarningsAsErrors=true
```

The script checks the release archive SHA-256 before restore and checks the restored archive again in an isolated cache before publishing the Native AOT consumer. The drill verifies the four fixture hashes before opening the files. For the next release update the shared version and NuGet.org digest in `scripts/ReleasedPackage.cs`, refresh the API pins, capture both pairs and copy them with their `.sha256` manifest into `Fixtures/LegacyR08`. Add the version to both fixture test classes.

The released reader checks the preserved pair, the current library's `RDBPAGE1` and `RDBRX003` copies, and a separate copy with catalog changes. Both readers must recover the expected rows and version. Opening must leave the files unchanged. The catalog drill checks the journal and checkpoint after adding a macro and schema and the checkpoint after dropping them.

To roll back, close all handles and restore the preserved pre-migration checkpoint and `.wal` directory together. This returns to the captured commit and does not recover post-migration writes. A successful old-package read of `RDBPAGE1` is not a blanket downgrade guarantee for later writes or data types. The current library rejects a restored legacy checkpoint paired with a newer WAL that has a gap (`LegacyMigrationTests`). See also the [cross-framework Native AOT exchange](cross-framework-storage.md) for typed table compatibility.
