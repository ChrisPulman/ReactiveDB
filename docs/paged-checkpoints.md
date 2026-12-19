# Paged checkpoints

Call `await database.CheckpointPagedAsync(cancellationToken)` to publish an opt-in paged checkpoint. Existing `CheckpointAsync` and commit writers retain their representation. Opening detects either representation and replays later journal segments. Publication uses the checkpoint gate, atomic sibling-file replacement and existing WAL pruning rules.

Version 1 pages contain 4096 bytes. Little-endian framing contains eight magic bytes `RDBPAGE1`, a 32-bit version, zero-based page number and page count, a 64-bit total payload length and a 32-bit chunk length. The 32-byte header precedes up to 4032 payload bytes with zero padding. A trailing 32-byte SHA-256 digest authenticates the first 4064 bytes, including framing and padding. The reconstructed payload begins with the SHA-256 digest of the complete JSON image, preventing splicing individually valid pages from different checkpoints. Pages must be ordered and complete; declared lengths and counts must agree with the physical file and runtime array bounds.

This is chunked checkpoint storage, not an incremental page engine: serialization and recovery still materialize the complete JSON payload in memory. There is no random-access query path, compression, encryption, or automatic format migration. SHA-256 detects accidental corruption and does not authenticate untrusted writers. Older versions cannot open paged files; publish a normal checkpoint before moving a database back to them.

## Generation 3 checkpoint files

Call `await database.CheckpointFormat3Async(cancellationToken)` to publish the opt-in allocated profile of format generation 3. Converting legacy, `RDBPAGE1`, or the original generation-3 image profile stages a new sibling and publishes it by replacement. Later allocated checkpoints update the file in place. Opening never upgrades a file; it probes for `RDBPAGE1` and `RDBRX003` at offset zero, then for a digest-valid `RDBRX003` slot at offset 16384 when neither magic matches. Legacy JSON cannot contain the raw zero bytes of a valid superblock.

Pages are 16384 bytes. Slots 0 and 1 use the 160-byte superblock layout in [Technical Specification 04.4](../TechnicalSpecification.md#044-proposed-paged-file-format). The magic is `RDBRX003`, major/minor are 3/0, and both feature masks are `0x4` for the allocated profile. The catalog root references the generation's directory and the allocation root references its map. The reclamation root is null (`0xffffffffffffffff`) because retirement state is in the map. The WAL boundary equals the commit sequence. All unused bytes are zero; SHA-256 covers the complete page with the digest field zeroed.

| Page kind | Payload after the two-byte little-endian version (`1`) |
| --- | --- |
| 1: Catalog | Ordered 24-byte entries: little-endian fragment page ID, allocation incarnation, and fragment byte length, each eight bytes. |
| 2: Data | Start of a run of checkpoint JSON bytes. JSON header and top-level table/sequence entries are partitioned independently; a fragment may include partial rows or values. |
| 4: Overflow | Continuation of a kind-2 fragment. |
| 6: Allocation map | One byte per page starting at page 2 up to the declared page count: `0` free, `1` reachable from this root, `2` retired but protected by the previous root. |

All data pages use the `RDBXP003` 96-byte header in 04.4. Flags are zero; encoded and decoded lengths match and include the version field. The allocation incarnation and creation generation both identify when the page was written. The owner is the chain's first page ID. The next-page field is null on the last page; all earlier pages carry exactly 16286 body bytes. Metadata chains use one kind throughout, and every member has the same incarnation as the chain root. Catalog and allocation map chains are created in the publication generation. Data fragments are at most 32572 bytes and may retain an older incarnation when their bytes are unchanged. The concatenated fragments reproduce the legacy checkpoint JSON without reflection-based codecs.

The first publication writes generation 1 in slot 0. An update reuses unchanged fragments, writes new pages only to currently free IDs or beyond the selected root's high-water mark, flushes those pages and then writes and flushes the alternate superblock. No cancellable write occurs after root publication starts. WAL1 keeps its existing encoding, but pruning stops at the older retained root so that a torn latest slot can recover the same committed transactions via replay. In-memory snapshots and backups own materialized data, not physical page references; they remain usable when pages are reused. The persisted map protects pages referenced by either on-disk recovery root. The physical file does not shrink when retired pages become free; only an interrupted append beyond the selected root's declared end can be truncated before retry.

Opening and `DatabaseIntegrity.CheckAsync` check both superblock slots, every reachable page in both valid allocation views, and the consistency of their allocation states. A slot with invalid magic or digest is ignored. A digest-valid but unsupported or inconsistent slot is rejected, as is corruption in reachable data. Recovery does not silently fall back from a valid root with damaged data. An unreferenced live page, a reused or cyclic reference, an out-of-range reference, or a reference to a free or retired page is an integrity error. Complete and partial bytes beyond the highest valid declared end are ignored as unpublished. The database identity is stable across generation-3 checkpoints and reopens, but not guaranteed across legacy checkpoint replacement, backup, restore, or independent copies.

The original generation-3 image profile (feature mask `0x1`) remains readable. Its catalog root is one kind-4 chain, its allocation and reclamation roots are null, and its declared count equals the complete physical page count. All pages use incarnation 1, creation generation 1 and owner 1. Each payload starts with a two-byte version (1) and six reserved zero bytes. The first payload also contains the eight-byte image length and the image's SHA-256 digest.

The allocated profile still serializes and reads the whole logical image in memory. Physical file size is limited by the runtime array length bound, and practical limits depend on available memory. It does not provide query-time page access, a binary columnar encoding, LSN-bearing WAL frames, encryption, or compression. Older packages cannot read the allocated feature. Publish a normal checkpoint before moving a database back to them.

### Recovery and scale drills

The Native AOT checkpoint drill in CI terminates a child writer at five pipe-synchronized boundaries: after the fragments, after the allocation map, before publishing the root, after the root flush, and after writing a reused page. It checks which root survived, recovers the exact acknowledged commit through the checkpoint and its retained WAL, validates both allocation views, and verifies that subsequent checkpoints can reuse space. This tests abrupt process termination, not loss of the host or storage device.

Run the same drill locally without AOT, or opt into the larger resource check:

```shell
dotnet run --project tests/ReactiveDB.CheckpointDrill -c Release -f net11.0
dotnet run --project tests/ReactiveDB.CheckpointDrill -c Release -f net11.0 -- --large
```

The large drill uses 256 MiB of logical ASCII row values and checkpoints eight successive edits to one row, alternating between two equally sized values. It checks that the checkpoint file stops growing after the sixth update and stays below 512 MiB, and verifies every recovered row byte. It requires 2 GiB free in the temporary directory and gives storage operations eight minutes. It checks ceilings of 3.5 GiB peak process working set, 2.5 GiB managed usage sampled every 50 ms, and 640 MiB retained managed memory after recovery. Samples can miss short-lived spikes. This drill is opt-in and does not run in ordinary CI.
