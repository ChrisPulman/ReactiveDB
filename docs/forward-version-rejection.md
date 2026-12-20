# Future storage versions

Opening a checksummed checkpoint, journal, paged checkpoint, or generation-3 superblock with an unsupported version throws `InvalidDataException`. Recovery does not publish an earlier prefix as a successful open or interpret an unknown format as legacy data. A checkpoint or journal payload tag from a newer version names that version and the supported range, for example `Trying to read a ReactiveDB checkpoint with format version 4, but this version of ReactiveDB can only read checkpoint versions 1 to 3.` The current reader supports checkpoint payload versions 1 to 3 and journal payload versions 1 to 2 (`CatalogFormatGateTests`).

ForwardVersionRejectionTests independently builds checksums and framing, verifies every committed file remains byte-for-byte intact after rejection, and restores the offending file to demonstrate complete history recovery. The journal case rejects the last segment after an earlier valid segment has been visited.

Keep the original files when investigating version incompatibility. Replace an incompatible file only with a verified matching copy from the same committed history.
