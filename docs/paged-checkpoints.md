# Paged checkpoints

Call `await database.CheckpointPagedAsync(cancellationToken)` to publish an opt-in paged checkpoint. Existing `CheckpointAsync` and commit writers retain their representation. Opening detects either representation and replays later journal segments. Publication uses the checkpoint gate, atomic sibling-file replacement and existing WAL pruning rules.

Version 1 pages contain 4096 bytes. Little-endian framing contains eight magic bytes `RDBPAGE1`, a 32-bit version, zero-based page number and page count, a 64-bit total payload length and a 32-bit chunk length. The 32-byte header precedes up to 4032 payload bytes with zero padding. A trailing 32-byte SHA-256 digest authenticates the first 4064 bytes, including framing and padding. The reconstructed payload begins with the SHA-256 digest of the complete JSON image, preventing splicing individually valid pages from different checkpoints. Pages must be ordered and complete; declared lengths and counts must agree with the physical file and runtime array bounds.

This is chunked checkpoint storage, not an incremental page engine: serialization and recovery still materialize the complete JSON payload in memory. There is no random-access query path, compression, encryption, or automatic format migration. SHA-256 detects accidental corruption and does not authenticate untrusted writers. Older versions cannot open paged files; publish a normal checkpoint before moving a database back to them.

## Generation 3 checkpoint files

Call `await database.CheckpointFormat3Async(cancellationToken)` to publish an opt-in checkpoint in the format generation 3 container described in TechnicalSpecification 04.4. It uses the same checkpoint gate, atomic sibling-file replacement and WAL pruning as the other checkpoint methods. Opening probes the eight-byte magic and selects the legacy, `RDBPAGE1` or `RDBRX003` decoder. Opening never rewrites or upgrades the file, and no existing method changes its output format.

The file contains 16384-byte pages. Pages 0 and 1 are superblock slots with magic `RDBRX003`, major format 3 and the 160-byte field layout from 04.4. Each slot carries a SHA-256 digest of the whole page computed with the digest bytes zeroed. The writer stages data pages, then writes slot 0 with root generation 1 and leaves slot 1 zero-filled. Reader feature mask bit 0 means that the catalog root references an overflow-value chain holding the complete checkpoint image. The writer feature mask also sets this bit. Allocation and reclamation roots are the null reference (all ones). The durable WAL boundary equals the checkpoint commit sequence. The superblock also records the commit identity, a random database identity and the physical page count.

Data pages start at page 2 with magic `RDBXP003` and the 96-byte header from 04.4. Each page uses kind 4 (overflow value), no flags, allocation incarnation 1, creation generation 1 and owner 1. Its page digest covers the whole page with the digest bytes zeroed. Payloads are uncompressed, so encoded and decoded lengths are equal. Every overflow payload starts with a two-byte version (1) and six reserved zero bytes. The first page also stores the eight-byte image length and the image's SHA-256 digest. Pages link through their next-page reference, and the last page uses the null reference.

The random database identity is assigned once per open database. Opening a generation 3 file carries the identity of the selected superblock only after its image is verified. Every generation 3 checkpoint published by that open database, including concurrent attempts, writes the same identity, so it stays stable across consecutive checkpoints, commits and reopening. A new database, or one opened from a legacy or `RDBPAGE1` file, receives a fresh identity that its first generation 3 checkpoint records. Identity preservation is not guaranteed across legacy or paged checkpoints, backup and restore, or independent copies. No public API exposes it, and it does not yet provide the lineage, WAL or failover semantics of TechnicalSpecification 03.1.

Recovery rejects a file before it parses the image unless all of these checks pass:

- The file length is a whole number of pages and at least three pages.
- A slot is ignored only when its magic or digest is invalid, which represents a torn or empty slot. A checksum-valid slot with an unknown major version, page size, reader feature or writer feature is rejected as unsupported. It does not fall back to an older root. Inconsistent fields, nonzero reserved bytes and equal valid generations are integrity errors. The highest valid generation is selected.
- References must lie inside the declared physical page count. A chain cannot revisit a page.
- Each page checksum is verified before its kind, flags, header size, identity, incarnation, generation, owner, lengths and zero padding are interpreted.
- The declared image length is bounded by the runtime array limit and must match the physical chain length before allocation. Every page must carry exactly its expected bytes, and the chain must end exactly at the image end.
- After reconstruction, the image digest must match and the image's commit sequence and identity must match the superblock.

All failures raise `InvalidDataException`.

This is a transitional profile. It does not implement the page engine. The image is still the complete JSON checkpoint and is materialized in memory. Catalog nodes, column segments, allocation maps, reclamation, copy-on-write root updates within a file, the binary WAL and compression are not implemented. Older packages cannot open these files. Publish a normal checkpoint before moving a database back to an older package.
