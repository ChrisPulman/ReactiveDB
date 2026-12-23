# Legacy persistence fixtures

All new checkpoint payloads use `ReactiveDB/Checkpoint4` and all new journal payloads use `ReactiveDB/WAL3`, regardless of catalog contents. Each stores the time-zone catalog string `2025b` immediately after its commit GUID fields. Readers reject a mismatching catalog version instead of interpreting persisted values under different rules. Supported older payloads remain readable without rewriting them. These payload tags do not change physical framing: legacy digest framing, `RDBPAGE1` and `RDBRX003` remain distinct existing container formats.

Released fixture tags below describe historical input files. New writes never return to Checkpoint2/WAL1 after schemas or macros are removed; downgrade requires restoration of a preserved compatible checkpoint and WAL pair.


`legacy.dbrx`, `00000000000000000002.wal` and `unknown.dbrx` in `tests/ReactiveDB.Tests/Fixtures/LegacyR08` are hand-constructed, pinned test vectors, not generated at test time. Each file contains the SHA-256 digest of its UTF-8 JSON payload followed by that payload. The legacy checkpoint stores version 1 of `items` with row `(1, original)`. The journal is version 2, refers to the GUID formed from the first 16 bytes of the legacy payload digest using .NET GUID byte ordering, and adds `(2, journal)`. Its commit GUID is `11111111-2222-3333-4444-555555555555`.

The recovery contract is that the public file API replays this segment over the legacy checkpoint, preserves both rows across a new checkpoint and reopen, and rejects a checksummed checkpoint with an unknown format identifier. The unknown fixture is an independent negative vector. These fixtures demonstrate the stated format compatibility; they are not captured artifacts from a previously released application.

## Migration to paged checkpoints

LegacyMigrationTests migrates these fixtures to the opt-in paged checkpoint with `CheckpointPagedAsync`. It reconstructs restart states before publication (legacy checkpoint, retained segment and an orphaned `<database>.<guid>.tmp` staged image), after publication before segment pruning, and after completion. Each state reopens with version 2, commit `11111111-2222-3333-4444-555555555555` and both rows. Opening leaves the checkpoint, the retained segment and the orphaned staged image byte-for-byte unchanged, and completes the migration on retry. After a later commit, restoring the pre-migration legacy checkpoint is rejected as a journal gap without modifying any file, and restoring the paged checkpoint recovers the later commit. This does not change the default checkpoint format.

These tests check the following TechnicalSpecification Chapter 04 rules:

- 04.5: legacy digest-framed JSON stays readable, and opening a file never rewrites or upgrades it.
- 04.2: replay skips covered segment versions and rejects a missing version rather than skipping it.
- 04.6: replaying the same committed boundary twice is idempotent, and redundant WAL retained after checkpoint publication is safe.

This is an in-place re-encoding of the current checkpoint as `RDBPAGE1` page framing. It is not the separate sibling-database migration proposed in 04.5, the generation-3 `RDBRX003` format in 04.4, or STORAGE-14 cancellation and disk-full coverage.

## Version contract

The on-disk versions are independent of NuGet versions and .NET target frameworks. File-backed recovery selects the checkpoint container first, verifies its integrity and checks the versioned payload before rebuilding state:

| Layer | Readable formats | Write policy |
| --- | --- | --- |
| Checkpoint payload | `ReactiveDB/1` derives its commit identity from the payload digest. Checkpoint2 stores the identity, Checkpoint3 supports catalog definitions and Checkpoint4 adds the IANA release. | All new checkpoints use `ReactiveDB/Checkpoint4`. |
| Checkpoint container | SHA-256-prefixed JSON; `RDBPAGE1` pages with header version 1; `RDBRX003` with the supported superblock version and feature profile | `CheckpointAsync` is digest-framed; `CheckpointPagedAsync` and `CheckpointFormat3Async` are explicit opt-ins. Opening never rewrites the format. |
| Journal segment | SHA-256-prefixed JSON containing the sequence, parent and commit identities. WAL1 is the original format, WAL2 adds definitions and WAL3 adds the IANA release. | All new segments use `ReactiveDB/WAL3`. Replay applies the contiguous uncovered chain and ignores segments already covered by the checkpoint. |

A file uses a newer payload version only when its catalog needs it, so files without user schemas or macros stay readable by the released packages. See [schemas](Schemas.md) for the catalog entries. [Future-version tests](forward-version-rejection.md) cover checksummed unknown checkpoint and WAL payloads and page headers. The generation-3 tests also reject unsupported superblock versions and feature masks. Unknown required versions are not interpreted as another writable format.

## Released package fixtures

`alpha1.dbrx` and `00000000000000000003.wal` in the same directory are bytes written by the released NuGet package `ReactiveDB` `0.0.1-alpha.1`, which is tag `v0.0.1-alpha.1` at commit `e8a5a86f470cbc977c039f917d93fa814cb0b001`. The `.nupkg` SHA-256 was `B80212BEFD46C24C47E4AE732BF8D4A1C384C1F9424445D49FE20460F564E711`, and its nuspec repository metadata records the same commit.

They were captured on 2026-12-18 by a throwaway `net10.0` console consumer kept outside the repository. It used `<PackageReference Include="ReactiveDB" Version="[0.0.1-alpha.1]" />`, a `nuget.config` that cleared every source except nuget.org, and no project reference. The consumer ran, in order:

1. `CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT)`
2. `INSERT INTO items VALUES (1, 'checkpoint')`
3. `CheckpointAsync`
4. `INSERT INTO items VALUES (2, 'journal')`

The result is a `ReactiveDB/Checkpoint2` checkpoint at version 2 and one `ReactiveDB/WAL1` segment at version 3 with commit `94c7d0bb-90ed-432c-8965-0c34e8d29d13`. The released package assigns random commit GUIDs, so rerunning the capture produces different bytes. The captured bytes are therefore pinned by SHA-256:

| File | Bytes | SHA-256 |
| --- | --- | --- |
| `alpha1.dbrx` | 168 | `219B6528DF1832282411D9B7C2B6A0FD890E4CC16D9B8A60AB329B117C2CD7FD` |
| `00000000000000000003.wal` | 169 | `10C7B55CC9FC4E58FBDAFB2045A676AC4F71671627B070A5BB1ABC9219954188` |

The alpha.2 and alpha.3 pairs were captured by the isolated .NET 10 Native AOT consumer in the drill below, using the same statements. Alpha.2 used `CheckpointAsync`; alpha.3 used its released `CheckpointPagedAsync` API. Each fixture `.wal` is copied into the database's `.wal` directory as `00000000000000000003.wal` before opening.

| Release tag | Source commit | NuGet package SHA-256 |
| --- | --- | --- |
| `v0.0.1-alpha.2` | `06bc86d20a3695b4cdb8e140435011d5e8835d51` | `029BBC41148613B716BCF05428BC8119A675719D8C33E7651689764A398FE36C` |
| `v0.0.1-alpha.3` | `9dbc531bfd4b72ef3284d6e1eec6310920b8fa46` | `EE896AD2DD6899F56B82FD8410DA4977F5EE4557EA41B0D3D820ED617E5AB114` |

| File | Bytes | SHA-256 |
| --- | --- | --- |
| `alpha2.dbrx` | 168 | `07A27141F8C002533A1C99D407192D267F59699122A6309255FFCC08C049C30F` |
| `alpha2.wal` | 169 | `AEE04510192631709ABD51F21571E777675C15C3454799DEAAF8CD3019F41322` |
| `alpha3.dbrx` | 4096 | `E59C4C9A4ADAA08C22B9659264EFA3046806D6AD5F67E38E067A0B21DDAF3ADB` |
| `alpha3.wal` | 169 | `33F7881F19FDF4D194EE572B96C9345225ED8E068C82892101E17E2654425DAD` |

`ReleasedPackageFixtureTests.CatalogFeaturesGateReleasedHistory` checks the current-library side of the catalog gate on each pair: the released files stay unchanged, new segments and checkpoints use WAL3 and Checkpoint4 for every catalog, and the checkpoint remains `ReactiveDB/Checkpoint4` after both are dropped. The TUnit suite reads every pair without modifying it and verifies all rows, sequence 3, and the exact commit from its released WAL. For each supported upgrade it reconstructs the on-disk states before publication (including an orphaned staging image), after replacement with the covered WAL still present, and after pruning. Each restart recovers the same commit without editing the files; retrying the checkpoint prunes the covered WAL. The alpha.1 case also injects real cancellation before publication, both before and after the paged image is staged. It verifies staging cleanup and a successful reopen and retry. These are process-level recovery states, not host power-loss evidence.

To reproduce a capture with new commit IDs, append `-- --capture 0.0.1-alpha.3 <new-directory>` to the first drill command below. This writes to a new directory instead of changing any pinned fixture.

## Released package rollback acceptance

`scripts/ReleasedStorageRollback.cs` runs the real pinned released package in a separate process. It runs in pull-request verification and needs network access to nuget.org:

```sh
dotnet run --file scripts/ReleasedStorageRollback.cs -p:TargetFramework=net10.0 -p:TreatWarningsAsErrors=true
dotnet run --file scripts/ReleasedStorageRollback.cs -p:TargetFramework=net11.0 -p:TreatWarningsAsErrors=true
```

Without `--capture`, it only writes in a unique temporary directory, which it removes on exit. It checks each fixture hash and generates an isolated consumer with an exact package reference, nuget.org as its only source, and its own package cache. It requires the pinned `.nupkg` SHA-256 before publishing each consumer as a Native AOT executable for the running target framework. For each release it rehearses both checkpoint targets on independent copies:

1. The released package opens the pair and reports version 3 with both rows. The checkpoint and segment stay byte-for-byte identical.
2. A preserved copy is kept as the rollback route. The current library publishes `RDBPAGE1` or `RDBRX003` and prunes the covered WAL. An allocated `RDBRX003` file with a single published superblock slot keeps that WAL until a second slot is published, so it can fall back if the newest slot is torn. While the WAL is kept, restoring the preserved checkpoint replays the complete history; once it is pruned, the restore is rejected as a journal gap.
3. All three released packages reject the migrated files. Alpha.3 recognizes the `RDBPAGE1` envelope but refuses the new payload inside. The drill checks the exact error and verifies that no files change.
4. The current library reopens both checkpoint targets without rewriting them, recovering the exact logical state.
5. On another copy, the current library adds a macro and a schema. Each released package refuses the resulting `ReactiveDB/WAL3` segment and, after `CheckpointAsync`, the `ReactiveDB/Checkpoint4` checkpoint, without changing any file. Alpha.1 and alpha.2 report `Unexpected journal format, version or parent commit.` and `Unsupported ReactiveDB checkpoint format.`; alpha.3 reports `Malformed recovery payload.` for both. Dropping both definitions does not restore released-reader compatibility: subsequent writes still use Checkpoint4/WAL3.
6. The released package opens the preserved copy and reports the exact pre-migration state. That copy stays unchanged.

To roll back, close all handles and restore the preserved pre-migration checkpoint and `.wal` directory together. This returns to the captured commit and does not recover post-migration writes. A successful old-package read of `RDBPAGE1` is not a blanket downgrade guarantee for later writes or data types. The current library rejects a restored legacy checkpoint paired with a newer WAL that has a gap (`LegacyMigrationTests`). See also the [cross-framework Native AOT exchange](cross-framework-storage.md) for typed table compatibility.
