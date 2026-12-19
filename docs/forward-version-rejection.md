# Future storage versions

Opening a checksummed checkpoint, journal, paged checkpoint, or generation-3 superblock with an unsupported version throws `InvalidDataException`. Recovery does not publish an earlier prefix as a successful open or interpret an unknown format as legacy data.

ForwardVersionRejectionTests independently builds checksums and framing, verifies every committed file remains byte-for-byte intact after rejection, and restores the offending file to demonstrate complete history recovery. The journal case rejects the last segment after an earlier valid segment has been visited.

Keep the original files when investigating version incompatibility. Replace an incompatible file only with a verified matching copy from the same committed history.
