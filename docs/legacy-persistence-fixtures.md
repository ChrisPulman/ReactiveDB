# Legacy persistence fixtures

The files in `tests/ReactiveDB.Tests/Fixtures/LegacyR08` are hand-constructed, pinned test vectors, not generated at test time. Each file contains the SHA-256 digest of its UTF-8 JSON payload followed by that payload. The legacy checkpoint stores version 1 of `items` with row `(1, original)`. The journal is version 2, refers to the GUID formed from the first 16 bytes of the legacy payload digest using .NET GUID byte ordering, and adds `(2, journal)`. Its commit GUID is `11111111-2222-3333-4444-555555555555`.

The recovery contract is that the public file API replays this segment over the legacy checkpoint, preserves both rows across a new checkpoint and reopen, and rejects a checksummed checkpoint with an unknown format identifier. The unknown fixture is an independent negative vector. These fixtures demonstrate the stated format compatibility; they are not captured artifacts from a previously released application.

## Migration to paged checkpoints

LegacyMigrationTests migrates these fixtures to the opt-in paged checkpoint with `CheckpointPagedAsync`. It reconstructs restart states before publication (legacy checkpoint, retained segment and an orphaned `<database>.<guid>.tmp` staged image), after publication before segment pruning, and after completion. Each state reopens with version 2, commit `11111111-2222-3333-4444-555555555555` and both rows. Opening leaves the checkpoint, the retained segment and the orphaned staged image byte-for-byte unchanged, and completes the migration on retry. After a later commit, restoring the pre-migration legacy checkpoint is rejected as a journal gap without modifying any file, and restoring the paged checkpoint recovers the later commit. This does not change the default checkpoint format.

These tests check the following TechnicalSpecification Chapter 04 rules:

- 04.5: legacy digest-framed JSON stays readable, and opening a file never rewrites or upgrades it.
- 04.2: replay skips covered segment versions and rejects a missing version rather than skipping it.
- 04.6: replaying the same committed boundary twice is idempotent, and redundant WAL retained after checkpoint publication is safe.

This is an in-place re-encoding of the current checkpoint as `RDBPAGE1` page framing. It is not the separate sibling-database migration proposed in 04.5, the generation-3 `RDBRX003` format in 04.4, or STORAGE-14 cancellation and disk-full coverage.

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

ReleasedPackageFixtureTests checks these hashes. It opens the pair with the current library, expects version 3, the commit above and both rows, and expects open to leave both files byte-for-byte unchanged. It then publishes either a default or a paged (`CheckpointPagedAsync`) checkpoint, expects the segment to be pruned, and reopens with the same logical state.
