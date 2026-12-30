# Legacy persistence fixtures

New payloads record the embedded time-zone release `2025b` immediately after their commit GUID fields. They use `ReactiveDB/Checkpoint4` and `ReactiveDB/WAL3` or a newer version that the catalog needs: Checkpoint5 and WAL4 for generated columns, Checkpoint6 and WAL5 for named types, Checkpoint7 and WAL6 for SQL tables with a durable identity, which every new SQL table has, Checkpoint8 and WAL7 for quoted names, Checkpoint9 and WAL8 for spatial, vector and collated indexes, and Checkpoint10 and WAL9 for roles. A file of another release opens, and [everything that depends on zone rules is rebuilt](ZoneMetadata.md#files-of-another-release). Supported older payloads remain readable without rewriting them. These payload tags do not change physical framing: legacy digest framing, `RDBPAGE1` and `RDBRX003` remain distinct existing container formats.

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
| Checkpoint payload | `ReactiveDB/1` derives its commit identity from the payload digest. Checkpoint2 stores the identity, Checkpoint3 supports catalog definitions, Checkpoint4 adds the IANA release and Checkpoint5 to Checkpoint10 add the features listed above. | New checkpoints use Checkpoint4 or the newer version that the catalog needs. |
| Checkpoint container | SHA-256-prefixed JSON; `RDBPAGE1` pages with header version 1; `RDBRX003` with the supported superblock version and feature profile | `CheckpointAsync` is digest-framed; `CheckpointPagedAsync` and `CheckpointFormat3Async` are explicit opt-ins. Opening never rewrites the format. |
| Journal segment | SHA-256-prefixed JSON containing the sequence, parent and commit identities. WAL1 is the original format, WAL2 adds definitions, WAL3 adds the IANA release and WAL4 to WAL9 add the features listed above. | New segments use WAL3 or the newer version that the catalog needs. Replay applies the contiguous uncovered chain and ignores segments already covered by the checkpoint. |

See [schemas](Schemas.md) for the catalog entries. [Future-version tests](forward-version-rejection.md) cover checksummed unknown checkpoint and WAL payloads and page headers. The generation-3 tests also reject unsupported superblock versions and feature masks. Unknown required versions are not interpreted as another writable format.

## Earlier payloads

`ZoneMetadataLegacyTests` constructs Checkpoint2/WAL1 and Checkpoint3/WAL2 pairs with known parent and commit GUIDs. Each checkpoint runs in digest and paged framing. The second pair carries a schema in the checkpoint and a macro in the journal. The test replays both rows, writes a third row, verifies the commit chain and zone metadata, checkpoints and reopens. The independent IANA 2024b vectors in `ZoneReleaseRecoveryTests` exercise different time-zone rules.

| File | Bytes | SHA-256 |
| --- | --- | --- |
| `double-keys.dbrx` | 511 | `F485CC8014FB7A822563ACCD5FB96C7F6BC6F2681F617CB8C029B49F9190CEFC` |
| `double-keys.wal` | 268 | `15DF898D6F0F5E09FCC354463FEADC82B89BBEC11BB1A4F8673F59A050E205A3` |

The `double-keys` pair was written on .NET 10 by the library at commit `ad2d1539`, before `DOUBLE` keys became exact. It holds indexed and unique `DOUBLE` columns with 0.3 and 0.1 + 0.2. `DoubleIdentityTests.EarlierFileGivesExactRows` checks that both values stay separate after opening, a checkpoint and a second opening. The segment is copied as `00000000000000000006.wal`.

## Released package fixtures

**Capture pending.** On 2026-12-30 the core version remained absent from the NuGet.org index during a 90-minute check ending at 14:07 UTC. No package or fixture digest has been recorded. The previous alpha files in the tree are obsolete. The procedure below describes the intended capture and acceptance checks.

The baseline is `ReactiveDB` `0.1.0-alpha.1` from commit `e2ba77553d26f0ef0dbebae0baf7ff8e910a38ef`. The capture command uses the released Native AOT consumer for both pairs. Commit IDs are random, so a new capture has different hashes.

```sh
dotnet run --file scripts/ReleasedStorageRollback.cs -c Release -p:TargetFramework=net10.0 -- --capture 0.1.0-alpha.1 <new-directory>
```

Before capture, obtain the core archive from NuGet.org and record its SHA-256 in the release entry in `scripts/ReleasedStorageRollback.cs`. The script refuses capture until that pin is present. Record the two simple history hashes from the capture output in the same entry, and verify both histories before replacing the obsolete fixtures. Add one entry for each subsequent `0.1.0-alpha.x` version.

The paged checkpoint contains row 1 at version 2. Journal 3 adds row 2. The generation-3 catalog checkpoint contains a schema, macro, view, sequence, unique index, foreign key, check constraint and wide values. Journal 12 inserts a row using the sequence. The fixture tests must copy each journal to the corresponding 20-digit version filename and check replay, interrupted publication, cancellation, pruning and the catalog after each supported checkpoint layout.

## Released package rollback acceptance

```sh
dotnet run --file scripts/ReleasedStorageRollback.cs -p:TargetFramework=net10.0 -p:TreatWarningsAsErrors=true
dotnet run --file scripts/ReleasedStorageRollback.cs -p:TargetFramework=net11.0 -p:TreatWarningsAsErrors=true
```

Without `--capture`, it only writes in a unique temporary directory, which it removes on exit. It checks each fixture hash and generates an isolated consumer with an exact package reference, nuget.org as its only source, and its own package cache. It requires the pinned `.nupkg` SHA-256 before publishing each consumer as a Native AOT executable for the running target framework. For each release it rehearses both checkpoint targets on independent copies:

1. The released package opens the pair and reports version 3 with both rows. The checkpoint and segment stay byte-for-byte identical.
2. A preserved copy is kept as the rollback route. The current library publishes `RDBPAGE1` or `RDBRX003` and prunes the covered WAL. An allocated `RDBRX003` file with a single published superblock slot keeps that WAL until a second slot is published, so it can fall back if the newest slot is torn. While the WAL is kept, restoring the preserved checkpoint replays the complete history; once it is pruned, the restore is rejected as a journal gap.
3. The released reader and the current reader each reopen both layouts, reporting the same rows and version without rewriting the files.
4. On a separate copy the current library adds a macro and schema, checkpoints, then drops both and checkpoints again. The released reader must recover versions 4 and 5 at the appropriate stages without changing the files.
5. The released reader opens the preserved pair again and reports the original state.

To roll back, close all handles and restore the preserved pre-migration checkpoint and `.wal` directory together. This returns to the captured commit and does not recover post-migration writes. A successful old-package read of `RDBPAGE1` is not a blanket downgrade guarantee for later writes or data types. The current library rejects a restored legacy checkpoint paired with a newer WAL that has a gap (`LegacyMigrationTests`). See also the [cross-framework Native AOT exchange](cross-framework-storage.md) for typed table compatibility.
